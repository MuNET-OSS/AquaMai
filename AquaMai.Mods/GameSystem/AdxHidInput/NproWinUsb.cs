using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

#nullable enable
namespace AquaMai.Mods.GameSystem.AdxHidInput;

/// <summary>NPro GAME 接口，独立持有一对 bulk 管道及各自的挂起请求。</summary>
internal sealed partial class NproWinUsb : IDisposable
{
    private const int Bulk = 2;
    private readonly SafeFileHandle _file;
    private readonly IntPtr _handle;
    private readonly Pipe _input;
    private readonly Pipe _output;
    private readonly object _lifetime = new();
    private volatile bool _closed;

    private sealed class Pipe(byte id)
    {
        internal readonly byte Id = id;
        internal readonly ManualResetEvent Completed = new(false);
        internal readonly OVERLAPPED[] Request = new OVERLAPPED[1];
    }

    internal bool IsOpen => !_closed;

    private NproWinUsb(SafeFileHandle file, IntPtr handle, byte input, byte output)
    {
        _file = file;
        _handle = handle;
        _input = new Pipe(input);
        _output = new Pipe(output);
    }

    /// <summary>只接受接口 0，且必须同时具备 bulk IN 和 OUT。</summary>
    internal static NproWinUsb Open(string path)
    {
        var file = CreateFileW(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
            IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, IntPtr.Zero);
        try
        {
            if (file.IsInvalid || !WinUsb_Initialize(file, out var handle))
                throw new Win32Exception(Marshal.GetLastWin32Error());

            try
            {
                if (!WinUsb_QueryInterfaceSettings(handle, 0, out var descriptor))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                if (descriptor.bInterfaceNumber != 0)
                    throw new InvalidOperationException("NPro GAME requires interface 0.");

                byte input = 0, output = 0;
                for (byte i = 0; i < descriptor.bNumEndpoints; i++)
                {
                    if (!WinUsb_QueryPipe(handle, 0, i, out var pipe))
                        throw new Win32Exception(Marshal.GetLastWin32Error());
                    if (pipe.PipeType != Bulk) continue;
                    if ((pipe.PipeId & 0x80) != 0) input = pipe.PipeId;
                    else output = pipe.PipeId;
                }
                if (input == 0 || output == 0)
                    throw new InvalidOperationException("NPro GAME requires both bulk IN and OUT endpoints.");
                return new NproWinUsb(file, handle, input, output);
            }
            catch
            {
                WinUsb_Free(handle);
                throw;
            }
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    /// <summary>返回实际读取的字节数，超时返回 0，断线返回 -1。</summary>
    internal int Read(byte[] buffer, int timeoutMs) => Transfer(_input, buffer, timeoutMs);

    /// <summary>返回实际写入的字节数，超时或断线返回 -1。</summary>
    internal int Write(byte[] frame, int timeoutMs) => Transfer(_output, frame, timeoutMs);

    private int Transfer(Pipe pipe, byte[] buffer, int timeoutMs)
    {
        // 每个方向同时最多挂起一个请求，等待输入时仍可发送灯光。
        lock (pipe)
        {
            if (_closed) return -1;
            pipe.Completed.Reset();
            pipe.Request[0] = new OVERLAPPED { hEvent = pipe.Completed.SafeWaitHandle.DangerousGetHandle() };
            var request = GCHandle.Alloc(pipe.Request, GCHandleType.Pinned);
            var data = default(GCHandle);
            try
            {
                data = GCHandle.Alloc(buffer, GCHandleType.Pinned);
                var pointer = data.AddrOfPinnedObject();
                var overlapped = request.AddrOfPinnedObject();
                var count = (uint)buffer.Length;
                uint transferred;
                lock (_lifetime)
                {
                    if (_closed) return -1;
                    var completed = pipe == _input
                        ? WinUsb_ReadPipe(_handle, pipe.Id, pointer, count, out transferred, overlapped)
                        : WinUsb_WritePipe(_handle, pipe.Id, pointer, count, out transferred, overlapped);
                    if (completed) return (int)transferred;
                    if (Marshal.GetLastWin32Error() != ERROR_IO_PENDING) return -1;
                }

                var signaled = false;
                var succeeded = false;
                try
                {
                    signaled = pipe.Completed.WaitOne(timeoutMs);
                }
                finally
                {
                    // 取消和完成可能同时发生。等待驱动归还缓冲区后才能解除固定。
                    if (!signaled) CancelIoEx(_file, overlapped);
                    succeeded = GetOverlappedResult(_file, overlapped, out transferred, true);
                }
                if (succeeded) return (int)transferred;
                var error = Marshal.GetLastWin32Error();
                return !signaled && pipe == _input && error == ERROR_OPERATION_ABORTED && !_closed ? 0 : -1;
            }
            finally
            {
                if (data.IsAllocated) data.Free();
                request.Free();
            }
        }
    }

    /// <summary>阻止新请求，取消挂起的读写，然后关闭设备。</summary>
    public void Dispose()
    {
        lock (_lifetime)
        {
            if (_closed) return;
            _closed = true;
            WinUsb_AbortPipe(_handle, _input.Id);
            WinUsb_AbortPipe(_handle, _output.Id);
            CancelIoEx(_file, IntPtr.Zero);
        }

        lock (_input)
        lock (_output)
        {
            _input.Completed.Dispose();
            _output.Completed.Dispose();
            WinUsb_Free(_handle);
            _file.Dispose();
        }
    }
}

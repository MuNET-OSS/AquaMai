using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using AquaMai;

#nullable enable
namespace PdxTouch.Smoke
{
    /// <summary>Exercises the PDX adapter inside the shipped mod without starting a USB worker.</summary>
    internal static class Program
    {
        /// <summary>Includes the protected device callbacks in the packaged assembly.</summary>
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        /// <summary>Sensor bits used by the synthetic transfers.</summary>
        private const ulong E1 = 1UL << 26;
        /// <summary>Second test sensor.</summary>
        private const ulong B1 = 1UL << 8;

        /// <summary>Loads the actual embedded assembly and drives two independent player slots.</summary>
        public static void Main()
        {
            AssemblyLoader.LoadAssemblies();
            var mods = AssemblyLoader.GetAssembly(AssemblyLoader.AssemblyName.Mods);
            Check(mods.GetReferencedAssemblies().All(a => a.Name != "PdxTouch.Core"), "Unexpected external PDX DLL");
            var board = mods.GetType("AquaMai.Mods.GameSystem.PdxTouch.PdxTouchDevice", true)!;
            var pathType = mods.GetType("AquaMai.Mods.GameSystem.Lib.WinUsbIo+DevicePath", true)!;
            var usb = mods.GetType("PdxTouch.UsbConnectionOptions", true)!;
            var touch = mods.GetType("PdxTouch.TouchSettings", true)!;
            var slotType = mods.GetType("AquaMai.Mods.GameSystem.ExclusiveTouch.ExclusiveTouchHost+DeviceSlot", true)!;
            var now = 1L;
            Func<long> clock = () => now;

            object Settings(float extra)
            {
                return Activator.CreateInstance(touch, 0f, 0f, 0f, 0f, 0f, extra, 20,
                    (ushort)0, (ushort)0, (ushort)1440, (ushort)1440, false)!;
            }

            object Connection(string identifier)
            {
                return Activator.CreateInstance(usb, (ushort)0x3356, (ushort)0x3003, identifier, null, null, 37, false)!;
            }

            object Slot(int player, object device)
            {
                var slot = Activator.CreateInstance(slotType, "PDX", player, "", null)!;
                slotType.GetField("device", Instance)!.SetValue(slot, device);
                return slot;
            }

            void Bind(object device, byte number)
            {
                var path = Activator.CreateInstance(pathType)!;
                pathType.GetProperty("InterfaceNumber")!.SetValue(path, number);
                Call(device, "ResolveEndpoint", path);
            }

            var first = Activator.CreateInstance(board, 0, Connection("first"), Settings(0), clock)!;
            var second = Activator.CreateInstance(board, 1, Connection("second"), Settings(0), clock)!;
            var player1 = Slot(0, first);
            var player2 = Slot(1, second);
            Bind(first, 1);
            Bind(second, 0);

            var packet = Report(760, 430);
            Call(first, "ReceiveReport", packet, 64);
            Check(Read(player1, 1) == 0 && Read(player1, 0) == B1, "Player isolation");
            Call(first, "ConfigureTouch", Settings(40));
            Check(Read(player1, 0) == (B1 | E1), "Held finger remap");
            var next = Connection("next");
            Call(first, "ConfigureConnection", next);
            Check(ReferenceEquals(board.GetProperty("ConnectionSettings")!.GetValue(first), next), "Staged USB policy");
            packet[1] = 4;
            Call(first, "ReceiveReport", packet, 64);
            Check(Read(player1, 0) == 0, "Release");
            packet = Report(720, 308);
            Call(first, "ReceiveReport", packet, 60);
            Check(Read(player1, 0) == 0, "Stale buffer tail");
            Call(first, "ReceiveReport", packet, 64);
            packet[1] = 4;
            Call(first, "ReceiveReport", packet, 64);
            Check(Read(player1, 1) == 0 && Read(player1, 0) == E1 && Read(player1, 0) == 0, "Latched pulse");

            var head = Report(720, 308);
            head[1] = 4;
            head[7] = 1;
            head[61] = 7;
            Call(second, "ReceiveReport", head, 64);
            Check(Read(player2, 1) == 0, "Incomplete AT32 frame");
            var tail = Report(760, 430);
            tail[2] = 2;
            tail[7] = 1;
            Call(second, "ReceiveReport", tail, 62);
            Check(Read(player2, 1) == (B1 | E1) && Read(player1, 0) == 0, "AT32 snapshot");
            now += Stopwatch.Frequency;
            Check(Read(player2, 1) == 0, "Polling timeout");
            Call(second, "ReceiveReport", head, 64);
            Call(second, "OnDeviceDisconnected");
            Bind(second, 0);
            Call(second, "ReceiveReport", tail, 64);
            Check(Read(player2, 1) == 0, "Orphan continuation after reconnect");

            var configured = Activator.CreateInstance(board, 0, "default")!;
            var defaults = board.GetProperty("CurrentTouchSettings")!.GetValue(configured)!;
            Check((float)touch.GetProperty("Radius")!.GetValue(defaults)! == 20f, "Host default radius");
            Console.WriteLine("PDX_PACKAGED_MOD_PASSED");
        }

        /// <summary>Constructs a synthetic modern transfer with one active slot.</summary>
        /// <param name="x">Horizontal position.</param>
        /// <param name="y">Vertical position.</param>
        /// <returns>A 64-byte report.</returns>
        private static byte[] Report(ushort x, ushort y)
        {
            var report = new byte[64];
            report[0] = 2;
            report[1] = 1;
            report[2] = 1;
            report[3] = (byte)x;
            report[4] = (byte)(x >> 8);
            report[5] = (byte)y;
            report[6] = (byte)(y >> 8);
            return report;
        }

        /// <summary>Invokes a callback in the loaded mod without referencing its standalone build output.</summary>
        /// <param name="target">Packaged device or slot.</param>
        /// <param name="method">Callback name.</param>
        /// <param name="args">Arguments for the callback.</param>
        /// <returns>The callback result.</returns>
        private static object? Call(object target, string method, params object[] args)
        {
            return target.GetType().GetMethod(method, Instance)!.Invoke(target, args);
        }

        /// <summary>Polls a player slot using the production provider callback.</summary>
        /// <param name="slot">Registered device slot.</param>
        /// <param name="player">Requested player number.</param>
        /// <returns>Current and accumulated sensor bits.</returns>
        private static ulong Read(object slot, int player)
        {
            return (ulong)Call(slot, "GetTouchState", player)!;
        }

        /// <summary>Stops at the first broken integration invariant.</summary>
        /// <param name="valid">Expected condition.</param>
        /// <param name="name">Failed operation.</param>
        /// <exception cref="InvalidOperationException">The assertion failed.</exception>
        private static void Check(bool valid, string name)
        {
            if (!valid)
            {
                throw new InvalidOperationException(name);
            }
        }
    }
}

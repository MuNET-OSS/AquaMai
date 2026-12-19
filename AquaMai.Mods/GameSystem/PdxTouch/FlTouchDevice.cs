using System;
using System.Collections.Generic;
using AquaMai.Mods.GameSystem.ExclusiveTouch;
using AquaMai.Mods.GameSystem.Lib;
using PdxTouchConfig = AquaMai.Mods.GameSystem.PdxTouch.PdxTouch;

namespace AquaMai.Mods.GameSystem.PdxTouch;

internal sealed class FlTouchDevice(int playerNo, string locationPath) : ExclusiveTouchBase(
    playerNo,
    vid: 0x227D,
    pid: 0x0103,
    identifier: locationPath,
    packetSize: 64,
    minX: 18432,
    minY: 0,
    maxX: 0,
    maxY: 32767,
    flip: true,
    PdxTouchConfig.radius,
    PdxTouchConfig.aAreaExtraRadius,
    PdxTouchConfig.bAreaExtraRadius,
    PdxTouchConfig.cAreaExtraRadius,
    PdxTouchConfig.dAreaExtraRadius,
    PdxTouchConfig.eAreaExtraRadius,
    timeoutMilliseconds: 100)
{
    internal enum ReportLayout
    {
        Eraser,
        Compact,
    }

    private const byte ReportId = 2;
    private const int SlotStart = 2;
    private const int EraserSlotSize = 10;
    private const int EraserSlotsPerReport = 6;
    private const int CompactSlotSize = 6;
    private const int CompactSlotsPerReport = 10;
    private const int DefaultReportDescriptorLength = 1024;
    private const int MaxReportDescriptorLength = 4096;
    private const uint UsageDigitizerFinger = 0x000D0022;
    private const uint UsageDigitizerWidth = 0x000D0048;
    private const uint UsageDigitizerHeight = 0x000D0049;
    private const uint UsageDigitizerContactId = 0x000D0051;
    private static readonly byte[] MultipleInputModeReport = { 0x04, 0x02, 0x00 };

    // 一帧可能会拆成多个报告连续发来，只有首个报告带触点总数。
    // WIN_Eraser=1 每包包含 6 个 10 字节槽位（含宽高面积）；
    // WIN_Eraser=0 每包包含 10 个 6 字节槽位（仅 status/id/X/Y）。
    private int remaining;
    private int reportSequence;
    private ReportLayout reportLayout = ReportLayout.Eraser;
    private int slotSize = EraserSlotSize;
    private int slotsPerReport = EraserSlotsPerReport;
    private readonly List<TouchUpdate> pendingUpdates = new(CompactSlotsPerReport * 4);
    private readonly List<TouchUpdate> releaseUpdates = new(CompactSlotsPerReport);
    private readonly object reportLock = new();

    protected override string DiagnosticName => "FL";

    protected override void OnDeviceConnected()
    {
        lock (reportLock)
        {
            ResetFrameState();
        }
    }

    protected override void OnDeviceDisconnected()
    {
        lock (reportLock)
        {
            ResetFrameState();
            // 断开后重置为默认布局，避免热插拔切换固件后沿用旧布局
            SetReportLayout(ReportLayout.Eraser);
        }
    }

    private void ResetFrameState()
    {
        // 只清空拆帧缓存，不重置已识别的布局，因为 TryConnectDevice 先调用 InitializeDevice 再调用 OnDeviceConnected
        remaining = 0;
        pendingUpdates.Clear();
        releaseUpdates.Clear();
    }

    private void SetReportLayout(ReportLayout layout)
    {
        reportLayout = layout;
        if (layout == ReportLayout.Compact)
        {
            slotSize = CompactSlotSize;
            slotsPerReport = CompactSlotsPerReport;
        }
        else
        {
            slotSize = EraserSlotSize;
            slotsPerReport = EraserSlotsPerReport;
        }
    }

    protected override TouchEndpoint ResolveEndpoint(WinUsbIo.DevicePath devicePath)
        => devicePath.InterfaceNumber == 0
            ? new TouchEndpoint(0, 0x81)
            : throw new InvalidOperationException($"FLTouch has unsupported interface {devicePath.InterfaceNumber}");

    protected override void InitializeDevice(WinUsbIo.Device device)
    {
        var reportInfo = new byte[2];
        if (!device.ControlTransfer(0xA1, 0x01, 0x0303, 0, reportInfo, 0, reportInfo.Length,
                out var reportInfoLength) ||
            reportInfoLength != reportInfo.Length || reportInfo[0] != 0x03)
        {
            throw new InvalidOperationException("FLTouch capability report query failed");
        }

        if (!device.ControlTransfer(0x21, 0x09, 0x0304, 0, MultipleInputModeReport, 0,
                MultipleInputModeReport.Length, out var lengthTransferred) ||
            lengthTransferred != MultipleInputModeReport.Length)
        {
            throw new InvalidOperationException("FLTouch multiple input mode setup failed");
        }

        var detected = DetectReportLayout(device, out var detectDetail);
        lock (reportLock)
        {
            SetReportLayout(detected);
        }

        if (ExclusiveTouchDiagnostics.Enabled)
        {
            ExclusiveTouchDiagnostics.Log(
                "FL player={0} layout={1} slotSize={2} slotsPerReport={3} detail={4}",
                PlayerNo + 1, detected, slotSize, slotsPerReport, detectDetail);
        }
    }

    private static ReportLayout DetectReportLayout(WinUsbIo.Device device, out string detail)
    {
        if (!TryReadHidReportDescriptor(device, out var descriptor, out var length, out var readError))
        {
            detail = $"read-failed({readError}),fallback=Eraser";
            return ReportLayout.Eraser;
        }

        if (TryParseReportLayout(descriptor, length, out var layout, out detail))
        {
            return layout;
        }

        detail = $"{detail},fallback=Eraser";
        return ReportLayout.Eraser;
    }

    private static bool TryReadHidReportDescriptor(WinUsbIo.Device device, out byte[] descriptor, out int length,
        out string error)
    {
        descriptor = null;
        length = 0;

        int requestLength = DefaultReportDescriptorLength;
        if (TryReadHidReportDescriptorLength(device, out var descriptorLength) &&
            descriptorLength > 0 && descriptorLength <= MaxReportDescriptorLength)
        {
            requestLength = descriptorLength;
        }

        var buffer = new byte[requestLength];
        // 标准 HID GET_DESCRIPTOR (Report=0x2200) 面向接口 0
        if (!device.ControlTransfer(0x81, 0x06, 0x2200, 0, buffer, 0, buffer.Length, out length) ||
            length <= 0)
        {
            error = $"len={length}";
            return false;
        }

        descriptor = buffer;
        error = null;
        return true;
    }

    private static bool TryReadHidReportDescriptorLength(WinUsbIo.Device device, out int descriptorLength)
    {
        descriptorLength = 0;
        var header = new byte[9];
        if (!device.ControlTransfer(0x80, 0x06, 0x0200, 0, header, 0, header.Length, out var headerLen) ||
            headerLen < 9 || header[1] != 0x02)
        {
            return false;
        }

        int totalLength = BitConverter.ToUInt16(header, 2);
        if (totalLength < 9 || totalLength > MaxReportDescriptorLength)
        {
            return false;
        }

        var config = new byte[totalLength];
        if (!device.ControlTransfer(0x80, 0x06, 0x0200, 0, config, 0, config.Length, out var configLen) ||
            configLen < 9)
        {
            return false;
        }

        return TryExtractHidReportDescriptorLength(config, configLen, targetInterface: 0, out descriptorLength);
    }

    internal static bool TryExtractHidReportDescriptorLength(byte[] configDescriptor, int length,
        byte targetInterface, out int descriptorLength)
    {
        descriptorLength = 0;
        if (configDescriptor == null || length <= 0 || length > configDescriptor.Length)
        {
            return false;
        }

        int offset = 0;
        int currentInterface = -1;
        while (offset + 2 <= length)
        {
            int bLength = configDescriptor[offset];
            if (bLength < 2 || offset + bLength > length)
            {
                break;
            }

            byte descriptorType = configDescriptor[offset + 1];
            if (descriptorType == 0x04 && bLength >= 9)
            {
                currentInterface = configDescriptor[offset + 2];
            }
            else if (descriptorType == 0x21 && currentInterface == targetInterface && bLength >= 9)
            {
                int numDescriptors = configDescriptor[offset + 5];
                int subOffset = offset + 6;
                for (int i = 0; i < numDescriptors && subOffset + 3 <= offset + bLength; i++, subOffset += 3)
                {
                    if (configDescriptor[subOffset] == 0x22)
                    {
                        descriptorLength = BitConverter.ToUInt16(configDescriptor, subOffset + 1);
                        return descriptorLength > 0;
                    }
                }
            }

            offset += bLength;
        }

        return false;
    }

    private struct HidGlobalState
    {
        public uint UsagePage;
        public int ReportSize;
        public int ReportCount;
        public int ReportId;
    }

    internal static bool TryParseReportLayout(byte[] descriptor, int length, out ReportLayout layout, out string detail)
    {
        layout = ReportLayout.Eraser;
        if (descriptor == null || length <= 0 || length > descriptor.Length)
        {
            detail = "empty-descriptor";
            return false;
        }

        var global = new HidGlobalState();
        var globalStack = new Stack<HidGlobalState>();
        var localUsages = new List<uint>(8);
        uint? usageMin = null;
        uint? usageMax = null;

        int collectionDepth = 0;
        int fingerDepth = -1;
        int currentFingerBits = 0;
        var fingerSlotBits = new List<int>(CompactSlotsPerReport);
        int contactIdCount = 0;
        bool hasContactSize = false;

        int pos = 0;
        while (pos < length)
        {
            byte prefix = descriptor[pos];
            if (prefix == 0xFE)
            {
                // 长项格式：0xFE + bDataSize + bLongItemTag + data
                if (pos + 3 > length)
                {
                    detail = $"truncated-long-item@{pos}";
                    return false;
                }

                int longSize = descriptor[pos + 1];
                if (pos + 3 + longSize > length)
                {
                    detail = $"truncated-long-data@{pos}";
                    return false;
                }

                pos += 3 + longSize;
                continue;
            }

            int sizeCode = prefix & 0x03;
            int dataSize = sizeCode == 3 ? 4 : sizeCode;
            if (pos + 1 + dataSize > length)
            {
                detail = $"truncated-item@{pos}";
                return false;
            }

            uint value = 0;
            for (int i = 0; i < dataSize; i++)
            {
                value |= (uint)descriptor[pos + 1 + i] << (8 * i);
            }

            int itemType = (prefix >> 2) & 0x03;
            int itemTag = (prefix >> 4) & 0x0F;

            if (itemType == 0)
            {
                // Main 项
                if (itemTag == 10)
                {
                    // Collection
                    collectionDepth++;
                    if (fingerDepth < 0 && ContainsUsage(localUsages, usageMin, usageMax, UsageDigitizerFinger))
                    {
                        fingerDepth = collectionDepth;
                        currentFingerBits = 0;
                    }
                }
                else if (itemTag == 8)
                {
                    // Input：仅统计目标 Report ID 2 的输入位宽，避免其他报告干扰
                    if (global.ReportId == ReportId)
                    {
                        int bits = global.ReportSize * global.ReportCount;
                        if (fingerDepth >= 0)
                        {
                            currentFingerBits += bits;
                        }

                        if (ContainsUsage(localUsages, usageMin, usageMax, UsageDigitizerContactId))
                        {
                            contactIdCount += global.ReportCount;
                        }

                        if (ContainsUsage(localUsages, usageMin, usageMax, UsageDigitizerWidth) ||
                            ContainsUsage(localUsages, usageMin, usageMax, UsageDigitizerHeight))
                        {
                            hasContactSize = true;
                        }
                    }
                }
                else if (itemTag == 12)
                {
                    // End Collection
                    if (fingerDepth == collectionDepth)
                    {
                        if (currentFingerBits > 0)
                        {
                            fingerSlotBits.Add(currentFingerBits);
                        }

                        fingerDepth = -1;
                        currentFingerBits = 0;
                    }

                    if (collectionDepth > 0)
                    {
                        collectionDepth--;
                    }
                }

                localUsages.Clear();
                usageMin = null;
                usageMax = null;
            }
            else if (itemType == 1)
            {
                // Global 项
                switch (itemTag)
                {
                    case 0:
                        global.UsagePage = value & 0xFFFF;
                        break;
                    case 7:
                        global.ReportSize = (int)value;
                        break;
                    case 8:
                        global.ReportId = (int)value;
                        break;
                    case 9:
                        global.ReportCount = (int)value;
                        break;
                    case 10:
                        globalStack.Push(global);
                        break;
                    case 11:
                        if (globalStack.Count > 0)
                        {
                            global = globalStack.Pop();
                        }
                        break;
                }
            }
            else if (itemType == 2)
            {
                // Local 项：4 字节为自带 Usage Page 的扩展用法，否则拼接当前全局 Usage Page
                uint fullUsage = dataSize == 4 ? value : (global.UsagePage << 16) | (value & 0xFFFF);
                switch (itemTag)
                {
                    case 0:
                        localUsages.Add(fullUsage);
                        break;
                    case 1:
                        usageMin = fullUsage;
                        break;
                    case 2:
                        usageMax = fullUsage;
                        break;
                }
            }

            pos += 1 + dataSize;
        }

        if (AllSlotsEqual(fingerSlotBits, 0, CompactSlotsPerReport, CompactSlotSize * 8))
        {
            layout = ReportLayout.Compact;
            detail = $"fingers={CompactSlotsPerReport}x{CompactSlotSize * 8}b";
            return true;
        }

        if (AllSlotsEqual(fingerSlotBits, 0, EraserSlotsPerReport, EraserSlotSize * 8))
        {
            layout = ReportLayout.Eraser;
            detail = $"fingers={EraserSlotsPerReport}x{EraserSlotSize * 8}b";
            return true;
        }

        // 部分固件会把 Contact Count 混入首个 Finger 集合，此时检查第 2 个槽开始的剩余槽位
        if (AllSlotsEqual(fingerSlotBits, 1, CompactSlotsPerReport, CompactSlotSize * 8))
        {
            layout = ReportLayout.Compact;
            detail = $"fingers-tail={CompactSlotsPerReport}x{CompactSlotSize * 8}b";
            return true;
        }

        if (AllSlotsEqual(fingerSlotBits, 1, EraserSlotsPerReport, EraserSlotSize * 8))
        {
            layout = ReportLayout.Eraser;
            detail = $"fingers-tail={EraserSlotsPerReport}x{EraserSlotSize * 8}b";
            return true;
        }

        // 未声明 Finger 集合时退回 Contact ID 数量与宽高字段判断
        if (contactIdCount == CompactSlotsPerReport && !hasContactSize)
        {
            layout = ReportLayout.Compact;
            detail = $"contact-ids={contactIdCount},hasSize=False";
            return true;
        }

        if (contactIdCount == EraserSlotsPerReport && hasContactSize)
        {
            layout = ReportLayout.Eraser;
            detail = $"contact-ids={contactIdCount},hasSize=True";
            return true;
        }

        detail = $"unmatched(len={length},fingers={fingerSlotBits.Count},ids={contactIdCount},hasSize={hasContactSize})";
        return false;
    }

    private static bool ContainsUsage(List<uint> usages, uint? usageMin, uint? usageMax, uint target)
    {
        for (int i = 0; i < usages.Count; i++)
        {
            if (usages[i] == target) return true;
        }

        return usageMin.HasValue && usageMax.HasValue && target >= usageMin.Value && target <= usageMax.Value;
    }

    private static bool AllSlotsEqual(List<int> slotBits, int startIndex, int expectedCount, int expectedBits)
    {
        if (slotBits.Count != expectedCount || startIndex >= slotBits.Count)
        {
            return false;
        }

        for (int i = startIndex; i < slotBits.Count; i++)
        {
            if (slotBits[i] != expectedBits) return false;
        }

        return true;
    }

    protected override void ReceiveReport(byte[] data, int bytesRead)
    {
        lock (reportLock)
        {
            if (bytesRead <= 0 || bytesRead > data.Length || data[0] != ReportId) return;

            // 只要求帧头和实际使用的槽位完整。报告截断时丢弃未完成的帧，允许省略尾部填充。
            reportSequence++;
            int required = SlotStart;
            if (bytesRead >= SlotStart)
            {
                int contacts = data[1] == 0 ? remaining : data[1];
                required += Math.Min(contacts, slotsPerReport) * slotSize;
            }

            if (bytesRead < required)
            {
                if (ExclusiveTouchDiagnostics.Enabled)
                {
                    ExclusiveTouchDiagnostics.Log(
                        "FL player={0} layout={1} report={2} {3} bytes={4} required={5} drop-pending={6}",
                        PlayerNo + 1, reportLayout, reportSequence,
                        bytesRead < SlotStart ? "truncated-header" : "truncated-slots",
                        bytesRead, required, pendingUpdates.Count);
                }
                ResetFrameState();
                return;
            }

            OnTouchData(data);
        }
    }

    protected override void OnTouchData(byte[] data)
    {
        var diagnosticsEnabled = ExclusiveTouchDiagnostics.Enabled;
        int count = data[1];
        int remainingBefore = remaining;
        if (count > 0)
        {
            if (remaining > 0 && diagnosticsEnabled)
            {
                ExclusiveTouchDiagnostics.Log(
                    "FL player={0} report={1} resync drop-pending={2}",
                    PlayerNo + 1, reportSequence, pendingUpdates.Count);
            }
            pendingUpdates.Clear();
            // 新帧的帧头。上一帧没收满就丢了，这里直接重置
            remaining = count;
        }
        else if (remaining <= 0)
        {
            // 从帧中间开始读，没有帧头，只能丢
            if (diagnosticsEnabled)
            {
                ExclusiveTouchDiagnostics.Log(
                    "FL player={0} report={1} zero-count-no-pending",
                    PlayerNo + 1, reportSequence);
            }
            return;
        }

        // 剩余数量之外的槽里是上一个报告的残留数据，不清零，读了会变成幻影触摸
        int take = Math.Min(remaining, slotsPerReport);
        var contacts = diagnosticsEnabled ? new System.Text.StringBuilder() : null;
        releaseUpdates.Clear();
        for (int i = 0; i < take; i++)
        {
            var index = SlotStart + i * slotSize;
            byte status = data[index];
            var fingerId = data[index + 1];
            ushort x = BitConverter.ToUInt16(data, index + 2);
            ushort y = BitConverter.ToUInt16(data, index + 4);

            bool isPressed;
            if (reportLayout == ReportLayout.Eraser)
            {
                ushort w = BitConverter.ToUInt16(data, index + 6);
                ushort h = BitConverter.ToUInt16(data, index + 8);

                // 一次触摸的状态序列是 04(有面积) -> 07 -> 04(面积归零) -> 00，
                // Tip Switch 位只在 07 出现。用面积判定比等 Tip Switch 早一帧
                // （4~8ms），抬起时面积归零和 Tip Switch 清零在同一帧，没有区别
                isPressed = w > 0 || h > 0;
                if (diagnosticsEnabled)
                {
                    if (contacts.Length > 0) contacts.Append(' ');
                    contacts.Append($"id={fingerId},st=0x{status:X2},p={isPressed},x={x},y={y},w={w},h={h}");
                }
            }
            else
            {
                // Compact 布局没有面积字段，直接按状态字节判定：0 为抬起，04/07 为按下或移动
                isPressed = status != 0;
                if (diagnosticsEnabled)
                {
                    if (contacts.Length > 0) contacts.Append(' ');
                    contacts.Append($"id={fingerId},st=0x{status:X2},p={isPressed},x={x},y={y}");
                }
            }
            var update = new TouchUpdate(x, y, fingerId, isPressed);
            pendingUpdates.Add(update);
            if (!isPressed)
            {
                releaseUpdates.Add(update);
            }
        }

        remaining -= take;
        if (diagnosticsEnabled)
        {
            ExclusiveTouchDiagnostics.Log(
                "FL player={0} layout={1} report={2} count={3} remaining={4}->{5} take={6} {7}",
                PlayerNo + 1, reportLayout, reportSequence, count, remainingBefore, remaining, take, contacts);
        }
        if (releaseUpdates.Count > 0)
        {
            HandleReleases(releaseUpdates);
        }
        if (remaining == 0)
        {
            HandleFrame(pendingUpdates);
            pendingUpdates.Clear();
        }
    }
}

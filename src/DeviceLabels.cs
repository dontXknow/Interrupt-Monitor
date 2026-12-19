using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;

namespace InterruptMonitor;

internal static class DeviceLabels
{
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Locate_DevNodeW(out uint node, string id, uint flags);

    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    private static extern uint CM_Get_DevNode_Status(out uint status, out uint problem, uint node, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Get_DevNode_Registry_PropertyW(uint node, uint property, out uint type,
        out uint value, ref uint length, uint flags);

    private static bool IsStarted(string id, out uint node)
    {
        const uint Started = 0x8, HasProblem = 0x400;
        // Flags = 0 excludes phantom nodes that still have registry entries.
        return CM_Locate_DevNodeW(out node, id, 0) == 0
            && CM_Get_DevNode_Status(out uint status, out uint problem, node, 0) == 0
            && (status & (Started | HasProblem)) == Started && problem == 0;
    }

    private static string Label(uint node, string[] ids)
    {
        bool IsClass(string code) => Array.Exists(ids,
            item => item.StartsWith(@"PCI\CC_" + code, StringComparison.OrdinalIgnoreCase));
        if (IsClass("03"))
            return "GPU";
        if (IsClass("0403"))
            return "HD-Audio";
        if (IsClass("0200"))
            return "LAN";
        if (!IsClass("0C03"))
            return "";
        const uint BusNumber = 0x16; // CM_DRP_BUSNUMBER
        uint size = sizeof(uint);
        return CM_Get_DevNode_Registry_PropertyW(node, BusNumber, out uint type, out uint bus, ref size, 0) == 0
            && type == 4 && size == sizeof(uint) ? $"USB (PCI {bus})" : "USB";
    }

    internal static ulong Mask(object? value)
    {
        if (value is int dword)
            return unchecked((uint)dword);
        if (value is long qword)
            return unchecked((ulong)qword);
        if (value is not byte[] { Length: > 0 and <= 8 } bytes)
            return 0;
        ulong result = 0;
        for (int i = 0; i < bytes.Length; i++)
            result |= (ulong)bytes[i] << (8 * i);
        return result;
    }

    private static bool Unavailable(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or SecurityException;

    // These are configured affinity masks, not attribution of individual interrupts.
    public static string[] Read(int count)
    {
        var result = new string[count];
        Array.Fill(result, "");
        var labels = new SortedSet<string>[count];
        for (int i = 0; i < count; i++)
            labels[i] = new SortedSet<string>(StringComparer.Ordinal);
        try
        {
            using var pci = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\PCI");
            if (pci == null)
                return result;
            foreach (string model in pci.GetSubKeyNames())
            {
                try
                {
                    using var device = pci.OpenSubKey(model);
                    if (device == null)
                        continue;
                    foreach (string instance in device.GetSubKeyNames())
                    {
                        try
                        {
                            string id = $@"PCI\{model}\{instance}";
                            if (!IsStarted(id, out uint node))
                                continue;
                            using var entry = device.OpenSubKey(instance);
                            if (entry?.GetValue("CompatibleIDs") is not string[] classes)
                                continue;
                            string name = Label(node, classes);
                            if (name.Length == 0)
                                continue;
                            using var policy = entry.OpenSubKey(@"Device Parameters\Interrupt Management\Affinity Policy");
                            if (policy?.GetValue("DevicePolicy") is not 4)
                                continue;
                            ulong mask = Mask(policy.GetValue("AssignmentSetOverride"));
                            for (int cpu = 0; cpu < count; cpu++)
                                if ((mask & (1UL << cpu)) != 0)
                                    labels[cpu].Add(name);
                        }
                        catch (Exception ex) when (Unavailable(ex)) { /* Removed or inaccessible device. */ }
                    }
                }
                catch (Exception ex) when (Unavailable(ex)) { /* Skip inaccessible PCI branch. */ }
            }
        }
        catch (Exception ex) when (Unavailable(ex) || ex is DllNotFoundException or EntryPointNotFoundException) { }
        for (int i = 0; i < count; i++)
            result[i] = string.Join(", ", labels[i]);
        return result;
    }
}

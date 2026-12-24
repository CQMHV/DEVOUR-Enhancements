// SPDX-License-Identifier: AGPL-3.0-only
using System.Runtime.InteropServices;

namespace Devour.Enhancements;

// Keep the Windows common dialog off Unity's update thread. Only the path crosses threads.
internal static class PresetDialog
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OpenFileName
    {
        public int Size;
        public IntPtr Owner, Instance;
        public string Filter;
        public IntPtr CustomFilter;
        public int MaxCustomFilter, FilterIndex;
        public IntPtr File;
        public int MaxFile;
        public IntPtr FileTitle;
        public int MaxFileTitle;
        public string Directory, Title;
        public uint Flags;
        public ushort FileOffset, ExtensionOffset;
        public string DefaultExtension;
        public IntPtr Data, Hook, Template, Reserved;
        public uint ReservedValue, FlagsEx;
    }

    [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool GetSaveFileNameW(ref OpenFileName dialog);
    [DllImport("comdlg32.dll")]
    private static extern uint CommDlgExtendedError();
    [DllImport("user32.dll")]
    private static extern IntPtr GetActiveWindow();

    internal static Task<string> Choose(string directory, string title)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var owner = GetActiveWindow();
        var result = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() =>
        {
            try { result.SetResult(Show(directory, title, owner)); }
            catch (Exception ex) { result.SetException(ex); }
        }) { IsBackground = true, Name = "DEVOUR preset file" };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        return result.Task;
    }

    private static string Show(string directory, string title, IntPtr owner)
    {
        const uint explorer = 0x80000, preserveDirectory = 8, hideReadOnly = 4, pathExists = 0x800,
            confirmOverwrite = 2;
        const int capacity = 32768;
        var buffer = Marshal.AllocHGlobal(capacity * sizeof(char));
        try
        {
            var name = "DEVOUR-Enhancements.json" + '\0';
            Marshal.Copy(name.ToCharArray(), 0, buffer, name.Length);
            var dialog = new OpenFileName
            {
                Size = Marshal.SizeOf<OpenFileName>(), Owner = owner, Title = title, Directory = directory,
                Filter = "JSON (*.json)\0*.json\0\0", FilterIndex = 1, DefaultExtension = "json",
                File = buffer, MaxFile = capacity,
                Flags = explorer | preserveDirectory | hideReadOnly | pathExists | confirmOverwrite
            };
            if (GetSaveFileNameW(ref dialog))
                return Marshal.PtrToStringUni(buffer);
            uint error = CommDlgExtendedError();
            if (error != 0) throw new IOException($"Common dialog error: {error}");
            return null;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }
}

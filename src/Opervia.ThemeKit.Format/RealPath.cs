using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Opervia.ThemeKit.Format;

/// <summary>
/// The real path of an open file or folder, every link resolved, asked of the OS by handle: it says where the opened
/// object is now, not where a path pointed when it was checked. Null when the OS can't say; callers then refuse.
/// Windows, Linux and macOS; elsewhere always null.
/// </summary>
internal static class RealPath
{
    /// <summary>The real path of the file or folder open as <paramref name="handle"/>, or null.</summary>
    public static string? Of(SafeFileHandle handle)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                return Windows.FinalPath(handle);
            }

            if (OperatingSystem.IsLinux())
            {
                // The kernel's link for an open descriptor names the object it refers to.
                return new FileInfo($"/proc/self/fd/{handle.DangerousGetHandle()}").LinkTarget;
            }

            if (OperatingSystem.IsMacOS())
            {
                return Mac.FullPath(handle);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DllNotFoundException or EntryPointNotFoundException)
        {
        }

        return null;
    }

    /// <summary>The real path of the folder at <paramref name="path"/>, or null: opened, then asked as <see cref="Of"/>.</summary>
    public static string? OfFolder(string path)
    {
        try
        {
            using var handle = OperatingSystem.IsWindows() ? Windows.OpenFolder(path) : Unix.OpenFolder(path);
            return handle.IsInvalid ? null : Of(handle);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    private static class Windows
    {
        private const uint FileShareAll = 0x1 | 0x2 | 0x4;
        private const uint OpenExisting = 3;
        private const uint FileFlagBackupSemantics = 0x02000000; // needed to open a folder

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(
            string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes, uint creationDisposition,
            uint flagsAndAttributes, IntPtr templateFile);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, [Out] char[] path, uint length, uint flags);

        public static SafeFileHandle OpenFolder(string path) =>
            CreateFileW(path, 0, FileShareAll, IntPtr.Zero, OpenExisting, FileFlagBackupSemantics, IntPtr.Zero);

        /// <summary>The normalised path with its drive letter, e.g. <c>\\?\C:\themes\t\assets\a.css</c>.</summary>
        public static string? FinalPath(SafeFileHandle handle)
        {
            var buffer = new char[512];
            while (true)
            {
                var length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Length, 0);
                if (length == 0)
                {
                    return null;
                }

                if (length < buffer.Length)
                {
                    return new string(buffer, 0, (int)length);
                }

                buffer = new char[length]; // too small: length is the size needed, with the terminating null
            }
        }
    }

    private static class Unix
    {
        private const int ReadOnly = 0; // O_RDONLY on Linux and macOS; opens a folder too

        [DllImport("libc", EntryPoint = "open", SetLastError = true)]
        private static extern int Open(string path, int flags);

        public static SafeFileHandle OpenFolder(string path) => new(Open(path, ReadOnly), ownsHandle: true);
    }

    private static class Mac
    {
        private const ushort AttrBitMapCount = 5;
        private const uint AttrCmnFullPath = 0x08000000; // the full path with every link resolved (getattrlist(2))

        [StructLayout(LayoutKind.Sequential)]
        private struct AttrList
        {
            public ushort BitmapCount;
            public ushort Reserved;
            public uint CommonAttr;
            public uint VolAttr;
            public uint DirAttr;
            public uint FileAttr;
            public uint ForkAttr;
        }

        [DllImport("libc", EntryPoint = "fgetattrlist", SetLastError = true)]
        private static extern int FGetAttrList(int fd, ref AttrList attrList, [Out] byte[] attrBuf, nuint attrBufSize, uint options);

        public static string? FullPath(SafeFileHandle handle)
        {
            var request = new AttrList { BitmapCount = AttrBitMapCount, CommonAttr = AttrCmnFullPath };
            var buffer = new byte[8192];
            if (FGetAttrList((int)handle.DangerousGetHandle(), ref request, buffer, (nuint)buffer.Length, 0) != 0)
            {
                return null;
            }

            // u_int32_t length, then an attrreference_t { int32_t offset from itself; u_int32_t length with the null }.
            var offset = 4 + BitConverter.ToInt32(buffer, 4);
            var length = (int)BitConverter.ToUInt32(buffer, 8) - 1;
            return offset < 12 || length < 1 || offset + length > buffer.Length
                ? null
                : System.Text.Encoding.UTF8.GetString(buffer, offset, length);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Windows_Explorer
{
    internal static class NativeIconHelper
    {
        private const uint ShgfiIcon = 0x000000100;
        private const uint ShgfiSmallIcon = 0x000000001;
        private const uint ShgfiOpenIcon = 0x000000002;
        private const uint ShgfiUseFileAttributes = 0x000000010;
        private const uint FileAttributeDirectory = 0x00000010;
        private const uint FileAttributeNormal = 0x00000080;
        private static readonly Dictionary<ImageList, Dictionary<string, int>> Cache =
            new Dictionary<ImageList, Dictionary<string, int>>();

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct ShellFileInfo
        {
            public IntPtr IconHandle;
            public int IconIndex;
            public uint Attributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string TypeName;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SHGetFileInfo(string path, uint fileAttributes,
            ref ShellFileInfo fileInfo, uint fileInfoSize, uint flags);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyIcon(IntPtr iconHandle);

        public static Icon GetFolderIcon()
        {
            var info = new ShellFileInfo();
            IntPtr result = SHGetFileInfo("folder", FileAttributeDirectory, ref info,
                (uint)Marshal.SizeOf(typeof(ShellFileInfo)), ShgfiIcon | ShgfiUseFileAttributes);
            if (result == IntPtr.Zero || info.IconHandle == IntPtr.Zero)
                return (Icon)SystemIcons.WinLogo.Clone();

            try
            {
                Icon borrowedIcon = Icon.FromHandle(info.IconHandle);
                return (Icon)borrowedIcon.Clone();
            }
            finally
            {
                DestroyIcon(info.IconHandle);
            }
        }

        public static int GetImageIndex(ImageList images, string path, bool isDirectory, bool open, bool drive)
        {
            string key;
            uint attributes;
            uint flags = ShgfiIcon | ShgfiSmallIcon;
            string iconPath = path;
            if (drive)
            {
                key = "drive:" + path;
                attributes = FileAttributeDirectory;
            }
            else if (isDirectory)
            {
                key = open ? "folder-open" : "folder-closed";
                attributes = FileAttributeDirectory;
                flags |= ShgfiUseFileAttributes;
                iconPath = "folder";
                if (open)
                    flags |= ShgfiOpenIcon;
            }
            else
            {
                string extension = Path.GetExtension(path).ToLowerInvariant();
                key = "file:" + (extension.Length == 0 ? "<none>" : extension);
                attributes = FileAttributeNormal;
                flags |= ShgfiUseFileAttributes;
                iconPath = extension.Length == 0 ? "file" + Path.DirectorySeparatorChar + "unknown" : "file" + extension;
            }

            lock (Cache)
            {
                Dictionary<string, int> imageCache;
                if (!Cache.TryGetValue(images, out imageCache))
                {
                    imageCache = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    Cache.Add(images, imageCache);
                }
                int cached;
                if (imageCache.TryGetValue(key, out cached))
                    return cached;

                var info = new ShellFileInfo();
                IntPtr result = SHGetFileInfo(iconPath, attributes, ref info,
                    (uint)Marshal.SizeOf(typeof(ShellFileInfo)), flags);
                int index;
                if (result != IntPtr.Zero && info.IconHandle != IntPtr.Zero)
                {
                    try
                    {
                        Icon borrowedIcon = Icon.FromHandle(info.IconHandle);
                        using (Icon clonedIcon = (Icon)borrowedIcon.Clone())
                            images.Images.Add(clonedIcon);
                        index = images.Images.Count - 1;
                    }
                    finally
                    {
                        DestroyIcon(info.IconHandle);
                    }
                }
                else
                {
                    images.Images.Add(isDirectory ? SystemIcons.WinLogo : SystemIcons.Application);
                    index = images.Images.Count - 1;
                }
                imageCache.Add(key, index);
                return index;
            }
        }
    }
}

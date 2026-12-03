using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualBasic.FileIO;

namespace Windows_Explorer
{
    internal sealed class ExplorerEntry
    {
        public string FullPath { get; set; }
        public string Name { get; set; }
        public bool IsDirectory { get; set; }
        public DateTime Modified { get; set; }
        public string Type { get; set; }
        public long Size { get; set; }
        public bool SizeAvailable { get; set; }
    }

    internal sealed class FileSystemService
    {
        public List<ExplorerEntry> GetEntries(string path)
        {
            var entries = new List<ExplorerEntry>();
            foreach (FileSystemInfo item in new DirectoryInfo(path).GetFileSystemInfos())
            {
                bool isDirectory = (item.Attributes & FileAttributes.Directory) != 0;
                long size = 0;
                bool sizeAvailable = true;
                string type = isDirectory ? "Dateiordner" : GetFileType(item.Extension);
                try
                {
                    if (!isDirectory)
                        size = ((FileInfo)item).Length;
                }
                catch (UnauthorizedAccessException)
                {
                    sizeAvailable = false;
                }
                catch (IOException)
                {
                    sizeAvailable = false;
                }

                entries.Add(new ExplorerEntry
                {
                    FullPath = item.FullName,
                    Name = item.Name,
                    IsDirectory = isDirectory,
                    Modified = item.LastWriteTime,
                    Type = type,
                    Size = size,
                    SizeAvailable = sizeAvailable
                });
            }
            return entries;
        }

        public List<string> GetDirectories(string path)
        {
            var directories = new List<string>();
            const FileAttributes compatibilityLinkAttributes = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint;

            foreach (string directory in Directory.GetDirectories(path))
            {
                FileAttributes attributes = File.GetAttributes(directory);
                if ((attributes & compatibilityLinkAttributes) == compatibilityLinkAttributes)
                    continue;
                directories.Add(directory);
            }

            return directories;
        }

        public string CreateNewFolder(string parentPath)
        {
            string baseName = "Neuer Ordner";
            string candidate = Path.Combine(parentPath, baseName);
            int index = 2;
            while (Directory.Exists(candidate) || File.Exists(candidate))
                candidate = Path.Combine(parentPath, baseName + " (" + index++ + ")");
            Directory.CreateDirectory(candidate);
            return candidate;
        }

        public void Rename(string path, string newName)
        {
            if (string.IsNullOrWhiteSpace(newName) || newName == "." || newName == ".." ||
                newName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                newName.IndexOf(Path.DirectorySeparatorChar) >= 0 ||
                newName.IndexOf(Path.AltDirectorySeparatorChar) >= 0)
                throw new ArgumentException("Der Name ist ungültig.");

            string destination = Path.Combine(Path.GetDirectoryName(path), newName);
            if (string.Equals(path, destination, StringComparison.OrdinalIgnoreCase))
                return;
            if (File.Exists(destination) || Directory.Exists(destination))
                throw new IOException("Ein Element mit diesem Namen ist bereits vorhanden.");

            if (Directory.Exists(path))
                Directory.Move(path, destination);
            else
                File.Move(path, destination);
        }

        public void Delete(string path, bool permanent)
        {
            if (Directory.Exists(path))
            {
                FileSystem.DeleteDirectory(path, UIOption.OnlyErrorDialogs,
                    permanent ? RecycleOption.DeletePermanently : RecycleOption.SendToRecycleBin);
            }
            else
            {
                FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs,
                    permanent ? RecycleOption.DeletePermanently : RecycleOption.SendToRecycleBin);
            }
        }

        public void Transfer(IEnumerable<string> paths, string destinationDirectory, bool move)
        {
            foreach (string source in paths)
            {
                if (string.IsNullOrWhiteSpace(source) || (!File.Exists(source) && !Directory.Exists(source)))
                    throw new IOException("Ein Element aus der Zwischenablage ist nicht mehr verfügbar.");

                string desired = Path.Combine(destinationDirectory, Path.GetFileName(source.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));
                if (string.Equals(Path.GetFullPath(source).TrimEnd(Path.DirectorySeparatorChar),
                    Path.GetFullPath(desired).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                    desired = GetCopyPath(desired);
                else if (File.Exists(desired) || Directory.Exists(desired))
                    desired = GetCopyPath(desired);

                if (Directory.Exists(source) && IsSameOrChildPath(destinationDirectory, source))
                    throw new IOException("Ein Ordner kann nicht in sich selbst oder einen Unterordner verschoben bzw. kopiert werden.");

                if (move)
                {
                    if (Directory.Exists(source))
                        FileSystem.MoveDirectory(source, desired, UIOption.OnlyErrorDialogs);
                    else
                        FileSystem.MoveFile(source, desired, UIOption.OnlyErrorDialogs);
                }
                else
                {
                    CopyTo(source, desired);
                }
            }
        }

        private static void CopyTo(string source, string destination)
        {
            if (Directory.Exists(source))
                CopyDirectory(source, destination);
            else
                File.Copy(source, destination, false);
        }

        private static void CopyDirectory(string source, string destination)
        {
            Directory.CreateDirectory(destination);
            foreach (string file in Directory.GetFiles(source))
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), false);
            foreach (string directory in Directory.GetDirectories(source))
                CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
        }

        private static bool IsSameOrChildPath(string candidate, string parent)
        {
            string fullCandidate = Path.GetFullPath(candidate).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string fullParent = Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return fullCandidate.StartsWith(fullParent, StringComparison.OrdinalIgnoreCase);
        }

        private static string GetCopyPath(string path)
        {
            string directory = Path.GetDirectoryName(path);
            string name = Path.GetFileName(path);
            string extension = Directory.Exists(path) ? string.Empty : Path.GetExtension(name);
            string stem = extension.Length == 0 ? name : name.Substring(0, name.Length - extension.Length);
            string candidate = Path.Combine(directory, stem + " - Kopie" + extension);
            int index = 2;
            while (File.Exists(candidate) || Directory.Exists(candidate))
                candidate = Path.Combine(directory, stem + " - Kopie (" + index++ + ")" + extension);
            return candidate;
        }

        private static string GetFileType(string extension)
        {
            if (string.IsNullOrEmpty(extension))
                return "Datei";
            return extension.TrimStart('.').ToUpperInvariant() + "-Datei";
        }
    }
}

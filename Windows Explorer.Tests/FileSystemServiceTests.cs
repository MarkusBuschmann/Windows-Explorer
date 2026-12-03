using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Windows_Explorer;

namespace Windows_Explorer.Tests
{
    [TestClass]
    public sealed class FileSystemServiceTests
    {
        private FileSystemService service;
        private string testRoot;

        [TestInitialize]
        public void SetUp()
        {
            service = new FileSystemService();
            testRoot = Path.Combine(Path.GetTempPath(), "WindowsExplorer.Tests." + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(testRoot);
        }

        [TestCleanup]
        public void CleanUp()
        {
            if (Directory.Exists(testRoot))
                Directory.Delete(testRoot, true);
        }

        [TestMethod]
        public void GetEntries_ReturnsDirectoryAndFileMetadata()
        {
            string folderPath = Directory.CreateDirectory(Path.Combine(testRoot, "Documents")).FullName;
            string filePath = Path.Combine(testRoot, "notes.txt");
            File.WriteAllText(filePath, "hello");

            var entries = service.GetEntries(testRoot);

            ExplorerEntry folder = entries.Single(entry => entry.Name == "Documents");
            Assert.IsTrue(folder.IsDirectory);
            Assert.AreEqual("Dateiordner", folder.Type);

            ExplorerEntry file = entries.Single(entry => entry.Name == "notes.txt");
            Assert.IsFalse(file.IsDirectory);
            Assert.AreEqual(5L, file.Size);
            Assert.IsTrue(file.SizeAvailable);
            Assert.AreEqual("TXT-Datei", file.Type);
            Assert.AreEqual(filePath, file.FullPath);
        }

        [TestMethod]
        public void GetDirectories_ReturnsOnlyChildDirectories()
        {
            string expected = Directory.CreateDirectory(Path.Combine(testRoot, "Child")).FullName;
            File.WriteAllText(Path.Combine(testRoot, "file.txt"), "contents");

            var directories = service.GetDirectories(testRoot);

            CollectionAssert.AreEqual(new[] { expected }, directories.ToArray());
        }

        [TestMethod]
        public void CreateNewFolder_AddsNumberWhenDefaultNameExists()
        {
            Directory.CreateDirectory(Path.Combine(testRoot, "Neuer Ordner"));

            string createdPath = service.CreateNewFolder(testRoot);

            Assert.AreEqual(Path.Combine(testRoot, "Neuer Ordner (2)"), createdPath);
            Assert.IsTrue(Directory.Exists(createdPath));
        }

        [TestMethod]
        public void Rename_ChangesFileNameAndPreservesContents()
        {
            string source = Path.Combine(testRoot, "old.txt");
            string expected = Path.Combine(testRoot, "new.txt");
            File.WriteAllText(source, "contents");

            service.Rename(source, "new.txt");

            Assert.IsFalse(File.Exists(source));
            Assert.AreEqual("contents", File.ReadAllText(expected));
        }

        [TestMethod]
        public void Rename_RejectsExistingDestination()
        {
            string source = Path.Combine(testRoot, "source.txt");
            File.WriteAllText(source, "source");
            File.WriteAllText(Path.Combine(testRoot, "existing.txt"), "existing");

            Assert.ThrowsExactly<IOException>(() => service.Rename(source, "existing.txt"));
            Assert.IsTrue(File.Exists(source));
        }

        [TestMethod]
        public void Transfer_CopyCreatesCopyNameOnConflictAndLeavesSource()
        {
            string source = Path.Combine(testRoot, "source.txt");
            string destination = Path.Combine(testRoot, "Destination");
            Directory.CreateDirectory(destination);
            File.WriteAllText(source, "source contents");
            File.WriteAllText(Path.Combine(destination, "source.txt"), "existing contents");

            service.Transfer(new[] { source }, destination, false);

            Assert.IsTrue(File.Exists(source));
            Assert.AreEqual("existing contents", File.ReadAllText(Path.Combine(destination, "source.txt")));
            Assert.AreEqual("source contents", File.ReadAllText(Path.Combine(destination, "source - Kopie.txt")));
        }

        [TestMethod]
        public void Transfer_RejectsCopyingDirectoryIntoItself()
        {
            string source = Directory.CreateDirectory(Path.Combine(testRoot, "Parent")).FullName;
            string child = Directory.CreateDirectory(Path.Combine(source, "Child")).FullName;

            Assert.ThrowsExactly<IOException>(() => service.Transfer(new[] { source }, child, false));
            Assert.IsTrue(Directory.Exists(source));
        }

        [TestMethod]
        public void Delete_PermanentlyRemovesFile()
        {
            string path = Path.Combine(testRoot, "delete.txt");
            File.WriteAllText(path, "to delete");

            service.Delete(path, true);

            Assert.IsFalse(File.Exists(path));
        }
    }
}

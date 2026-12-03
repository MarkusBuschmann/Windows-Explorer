using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Windows_Explorer
{
    public sealed class Form1 : Form
    {
        private readonly FileSystemService fileSystem = new FileSystemService();
        private readonly List<string> backHistory = new List<string>();
        private readonly ImageList treeImages = new ImageList();
        private readonly ImageList listImages = new ImageList();
        private readonly ListViewColumnSorter sorter = new ListViewColumnSorter();
        private readonly List<ExplorerEntry> currentEntries = new List<ExplorerEntry>();
        private ToolStrip toolStrip;
        private ToolStripButton backButton;
        private ToolStripButton forwardButton;
        private ToolStripButton upButton;
        private ToolStripButton refreshButton;
        private ToolStripTextBox addressBox;
        private ToolStripTextBox searchBox;
        private TreeView treeView;
        private ListView listView;
        private ToolStripStatusLabel folderStatus;
        private ToolStripStatusLabel selectionStatus;
        private string currentPath;
        private int historyIndex = -1;
        private bool synchronizingTreeSelection;
        private ListViewItem dragSourceItem;
        private bool internalDropHandled;
        private TreeNode dragTargetNode;
        private TreeNode contextTreeNode;
        private Color dragTargetBackColor;
        private Color dragTargetForeColor;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct ShellExecuteInfo
        {
            public int Size;
            public uint Mask;
            public IntPtr Window;
            [MarshalAs(UnmanagedType.LPTStr)] public string Verb;
            [MarshalAs(UnmanagedType.LPTStr)] public string File;
            [MarshalAs(UnmanagedType.LPTStr)] public string Parameters;
            [MarshalAs(UnmanagedType.LPTStr)] public string Directory;
            public int Show;
            public IntPtr Instance;
            public IntPtr IdList;
            [MarshalAs(UnmanagedType.LPTStr)] public string Class;
            public IntPtr ClassKey;
            public uint HotKey;
            public IntPtr IconOrMonitor;
            public IntPtr Process;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ShellExecuteEx(ref ShellExecuteInfo info);

        public Form1()
        {
            InitializeExplorerUi();
            InitializeDriveTree();
            string start = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!Directory.Exists(start))
                start = Path.GetPathRoot(Environment.SystemDirectory);
            NavigateTo(start, true);
        }

        private void InitializeExplorerUi()
        {
            Text = "Explorer";
            Width = 1100;
            Height = 720;
            MinimumSize = new Size(760, 480);
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;
            Font = SystemFonts.MessageBoxFont;
            Icon = NativeIconHelper.GetFolderIcon();

            treeImages.ColorDepth = ColorDepth.Depth32Bit;
            treeImages.ImageSize = new Size(16, 16);
            listImages.ColorDepth = ColorDepth.Depth32Bit;
            listImages.ImageSize = new Size(16, 16);

            toolStrip = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(6, 4, 6, 4), Dock = DockStyle.Top };
            backButton = AddButton("◀", "Zurück", delegate { GoHistory(-1); });
            forwardButton = AddButton("▶", "Vorwärts", delegate { GoHistory(1); });
            upButton = AddButton("⬆", "Eine Ebene hoch", GoUp);
            refreshButton = AddButton("⟳", "Aktualisieren", RefreshFolder);
            toolStrip.Items.Add(new ToolStripSeparator());
            addressBox = new ToolStripTextBox { AutoSize = false, Width = 410, ToolTipText = "Pfad eingeben und Enter drücken" };
            addressBox.KeyDown += AddressKeyDown;
            toolStrip.Items.Add(addressBox);
            var goButton = new ToolStripButton("Öffnen") { ToolTipText = "Pfad öffnen" };
            goButton.Click += delegate { NavigateTo(addressBox.Text, true); };
            toolStrip.Items.Add(goButton);
            toolStrip.Items.Add(new ToolStripSeparator());
            toolStrip.Items.Add(new ToolStripLabel("Suchen:"));
            searchBox = new ToolStripTextBox { AutoSize = false, Width = 190, ToolTipText = "Im aktuellen Ordner filtern" };
            searchBox.TextChanged += SearchTextChanged;
            toolStrip.Items.Add(searchBox);
            Controls.Add(toolStrip);

            var split = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1 };
            treeView = new TreeView { Dock = DockStyle.Fill, HideSelection = false, ImageList = treeImages, BorderStyle = BorderStyle.None, ShowLines = false };
            treeView.BeforeExpand += TreeBeforeExpand;
            treeView.AfterExpand += TreeAfterExpand;
            treeView.AfterCollapse += TreeAfterCollapse;
            treeView.AfterSelect += TreeAfterSelect;
            treeView.LabelEdit = true;
            treeView.AfterLabelEdit += TreeAfterLabelEdit;
            treeView.MouseDown += TreeMouseDown;
            treeView.ContextMenuStrip = CreateTreeContextMenu();
            treeView.AllowDrop = true;
            treeView.DragEnter += TreeDragEnter;
            treeView.DragOver += TreeDragOver;
            treeView.DragLeave += TreeDragLeave;
            treeView.DragDrop += TreeDragDrop;
            split.Panel1.Controls.Add(treeView);
            listView = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                HideSelection = false,
                MultiSelect = true,
                LabelEdit = true,
                SmallImageList = listImages,
                BorderStyle = BorderStyle.None,
                Sorting = SortOrder.None
            };
            listView.Columns.Add("Name", 360);
            listView.Columns.Add("Änderungsdatum", 155);
            listView.Columns.Add("Typ", 150);
            listView.Columns.Add("Größe", 105, HorizontalAlignment.Right);
            listView.ColumnClick += ListColumnClick;
            listView.ItemActivate += ListItemActivate;
            listView.SelectedIndexChanged += SelectionChanged;
            listView.AfterLabelEdit += RenameAfterLabelEdit;
            listView.MouseDown += ListMouseDown;
            listView.ItemDrag += ListItemDrag;
            listView.AllowDrop = true;
            listView.DragEnter += ListDragEnter;
            listView.DragOver += ListDragOver;
            listView.DragDrop += ListDragDrop;
            listView.ContextMenuStrip = CreateContextMenu();
            split.Panel2.Controls.Add(listView);
            Controls.Add(split);
            split.SplitterDistance = 270;
            split.BringToFront();

            var status = new StatusStrip { SizingGrip = true };
            folderStatus = new ToolStripStatusLabel("Bereit") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
            selectionStatus = new ToolStripStatusLabel("Keine Auswahl");
            status.Items.Add(folderStatus);
            status.Items.Add(new ToolStripStatusLabel(" | "));
            status.Items.Add(selectionStatus);
            Controls.Add(status);
            status.BringToFront();
            KeyDown += FormKeyDown;
        }

        private ToolStripButton AddButton(string text, string hint, Action action)
        {
            var button = new ToolStripButton(text) { ToolTipText = hint, DisplayStyle = ToolStripItemDisplayStyle.Text };
            button.Click += delegate { action(); };
            toolStrip.Items.Add(button);
            return button;
        }

        private void InitializeDriveTree()
        {
            treeView.BeginUpdate();
            try
            {
                foreach (DriveInfo drive in DriveInfo.GetDrives())
                {
                    string path = drive.Name;
                    int image = NativeIconHelper.GetImageIndex(treeImages, path, true, false, true);
                    var node = new TreeNode(path) { Tag = path, ImageIndex = image, SelectedImageIndex = image };
                    node.Nodes.Add(new TreeNode(""));
                    treeView.Nodes.Add(node);
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                ShowFileError(ex);
            }
            catch (IOException ex)
            {
                ShowFileError(ex);
            }
            finally
            {
                treeView.EndUpdate();
            }
        }

        private void TreeBeforeExpand(object sender, TreeViewCancelEventArgs e)
        {
            if (e.Node.Nodes.Count != 1 || e.Node.Nodes[0].Tag != null)
                return;
            string path = e.Node.Tag as string;
            if (path == null)
                return;
            e.Node.Nodes.Clear();
            try
            {
                foreach (string directory in fileSystem.GetDirectories(path))
                    AddDirectoryNode(e.Node, directory);
            }
            catch (UnauthorizedAccessException ex)
            {
                e.Node.Nodes.Add(new TreeNode(""));
                ShowFileError(ex);
            }
            catch (IOException ex)
            {
                e.Node.Nodes.Add(new TreeNode(""));
                ShowFileError(ex);
            }
        }

        private void AddDirectoryNode(TreeNode parent, string path)
        {
            int image = NativeIconHelper.GetImageIndex(treeImages, path, true, false, false);
            var node = new TreeNode(Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar)))
            {
                Tag = path,
                ImageIndex = image,
                SelectedImageIndex = image
            };
            node.Nodes.Add(new TreeNode(""));
            parent.Nodes.Add(node);
        }

        private void TreeAfterExpand(object sender, TreeViewEventArgs e)
        {
            string path = e.Node.Tag as string;
            if (path == null)
                return;
            bool drive = e.Node.Parent == null;
            int image = NativeIconHelper.GetImageIndex(treeImages, path, true, !drive, drive);
            e.Node.ImageIndex = image;
            e.Node.SelectedImageIndex = image;
        }

        private void TreeAfterCollapse(object sender, TreeViewEventArgs e)
        {
            string path = e.Node.Tag as string;
            if (path == null)
                return;
            bool drive = e.Node.Parent == null;
            int image = NativeIconHelper.GetImageIndex(treeImages, path, true, false, drive);
            e.Node.ImageIndex = image;
            e.Node.SelectedImageIndex = image;
        }

        private void TreeAfterSelect(object sender, TreeViewEventArgs e)
        {
            if (synchronizingTreeSelection)
                return;

            string path = e.Node.Tag as string;
            if (!string.IsNullOrEmpty(path))
                NavigateTo(path, true);
        }

        private void SynchronizeTreeSelection(string path)
        {
            string rootPath = Path.GetPathRoot(path);
            if (string.IsNullOrEmpty(rootPath))
                return;

            TreeNode currentNode = treeView.Nodes.Cast<TreeNode>()
                .FirstOrDefault(node => string.Equals((string)node.Tag, rootPath, StringComparison.OrdinalIgnoreCase));
            if (currentNode == null)
                return;

            synchronizingTreeSelection = true;
            try
            {
                currentNode.Expand();
                string relativePath = path.Substring(rootPath.Length);
                string accumulatedPath = rootPath;
                string[] segments = relativePath.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                    StringSplitOptions.RemoveEmptyEntries);

                foreach (string segment in segments)
                {
                    accumulatedPath = Path.Combine(accumulatedPath, segment);
                    currentNode.Expand();
                    string expectedPath = accumulatedPath;
                    TreeNode child = currentNode.Nodes.Cast<TreeNode>()
                        .FirstOrDefault(node => string.Equals(node.Tag as string, expectedPath, StringComparison.OrdinalIgnoreCase));
                    if (child == null)
                        return;
                    currentNode = child;
                }

                treeView.SelectedNode = currentNode;
                currentNode.EnsureVisible();
            }
            finally
            {
                synchronizingTreeSelection = false;
            }
        }

        private void NavigateTo(string path, bool addHistory)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;
            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim().Trim('"')));
                if (!Directory.Exists(fullPath))
                {
                    ShowMessage("Der Ordner wurde nicht gefunden oder ist nicht verfügbar.");
                    return;
                }
                if (addHistory && !string.Equals(currentPath, fullPath, StringComparison.OrdinalIgnoreCase))
                {
                    if (historyIndex < backHistory.Count - 1)
                        backHistory.RemoveRange(historyIndex + 1, backHistory.Count - historyIndex - 1);
                    backHistory.Add(fullPath);
                    historyIndex = backHistory.Count - 1;
                }
                string previousPath = currentPath;
                currentPath = fullPath;
                addressBox.Text = fullPath;
                if (!LoadFolder())
                {
                    currentPath = previousPath;
                    addressBox.Text = previousPath ?? string.Empty;
                    UpdateNavigationButtons();
                    return;
                }
                SynchronizeTreeSelection(fullPath);
                UpdateNavigationButtons();
            }
            catch (UnauthorizedAccessException ex)
            {
                ShowFileError(ex);
            }
            catch (IOException ex)
            {
                ShowFileError(ex);
            }
            catch (ArgumentException ex)
            {
                ShowMessage(ex.Message);
            }
        }

        private bool LoadFolder()
        {
            if (string.IsNullOrEmpty(currentPath))
                return false;
            try
            {
                List<ExplorerEntry> entries = fileSystem.GetEntries(currentPath);
                currentEntries.Clear();
                currentEntries.AddRange(entries);
                Text = Path.GetFileName(currentPath.TrimEnd(Path.DirectorySeparatorChar)) + " - Explorer";
                if (Text.StartsWith(" - ", StringComparison.Ordinal))
                    Text = currentPath + " - Explorer";
                RenderEntries();
                UpdateStatus();
                return true;
            }
            catch (UnauthorizedAccessException ex)
            {
                ShowFileError(ex);
                return false;
            }
            catch (IOException ex)
            {
                ShowFileError(ex);
                return false;
            }
        }

        private void RenderEntries()
        {
            listView.BeginUpdate();
            try
            {
                listView.Items.Clear();
                string filter = searchBox.Text.Trim();
                IEnumerable<ExplorerEntry> entries = currentEntries;
                if (filter.Length > 0)
                    entries = entries.Where(entry => entry.Name.IndexOf(filter, StringComparison.CurrentCultureIgnoreCase) >= 0);
                foreach (ExplorerEntry entry in entries)
                {
                    int image = NativeIconHelper.GetImageIndex(listImages, entry.FullPath, entry.IsDirectory, false, false);
                    var item = new ListViewItem(entry.Name, image) { Tag = entry };
                    item.SubItems.Add(entry.Modified.ToString("g"));
                    item.SubItems.Add(entry.Type);
                    item.SubItems.Add(entry.IsDirectory ? string.Empty : entry.SizeAvailable ? FormatSize(entry.Size) : "Unbekannt");
                    listView.Items.Add(item);
                }
                listView.ListViewItemSorter = sorter;
                listView.Sort();
            }
            finally
            {
                listView.EndUpdate();
            }
        }

        private void ClearFolderAfterError()
        {
            currentEntries.Clear();
            listView.Items.Clear();
            folderStatus.Text = "Ordner nicht verfügbar";
            UpdateStatus();
        }

        private void RefreshFolder()
        {
            LoadFolder();
        }

        private void GoUp()
        {
            if (string.IsNullOrEmpty(currentPath))
                return;
            DirectoryInfo parent = new DirectoryInfo(currentPath).Parent;
            if (parent != null)
                NavigateTo(parent.FullName, true);
        }

        private void GoHistory(int delta)
        {
            int next = historyIndex + delta;
            if (next < 0 || next >= backHistory.Count)
                return;
            historyIndex = next;
            NavigateTo(backHistory[historyIndex], false);
            UpdateNavigationButtons();
        }

        private void UpdateNavigationButtons()
        {
            backButton.Enabled = historyIndex > 0;
            forwardButton.Enabled = historyIndex >= 0 && historyIndex < backHistory.Count - 1;
            upButton.Enabled = !string.IsNullOrEmpty(currentPath) && new DirectoryInfo(currentPath).Parent != null;
        }

        private void SearchTextChanged(object sender, EventArgs e)
        {
            RenderEntries();
        }

        private void AddressKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                NavigateTo(addressBox.Text, true);
                e.SuppressKeyPress = true;
            }
        }

        private void FormKeyDown(object sender, KeyEventArgs e)
        {
            if (addressBox.TextBox.Focused || searchBox.TextBox.Focused)
                return;

            if (e.Control && e.KeyCode == Keys.C)
                CopySelection(false);
            else if (e.Control && e.KeyCode == Keys.X)
                CopySelection(true);
            else if (e.Control && e.KeyCode == Keys.V)
                PasteFiles();
            else if (e.Control && e.KeyCode == Keys.A)
            {
                foreach (ListViewItem item in listView.Items)
                    item.Selected = true;
            }
            else if (e.KeyCode == Keys.Delete)
                DeleteSelection((e.Modifiers & Keys.Shift) == Keys.Shift);
            else if (e.KeyCode == Keys.F2)
                RenameSelection();
            else if (e.KeyCode == Keys.F5)
                RefreshFolder();
            else if (e.KeyCode == Keys.Back)
                GoUp();
            else
                return;
            e.SuppressKeyPress = true;
            e.Handled = true;
        }

        private ContextMenuStrip CreateContextMenu()
        {
            var menu = new ContextMenuStrip();
            AddMenuItem(menu, "Öffnen", delegate { OpenSelection(); });
            menu.Items.Add(new ToolStripSeparator());
            AddMenuItem(menu, "Ausschneiden", delegate { CopySelection(true); });
            AddMenuItem(menu, "Kopieren", delegate { CopySelection(false); });
            AddMenuItem(menu, "Einfügen", delegate { PasteFiles(); });
            menu.Items.Add(new ToolStripSeparator());
            AddMenuItem(menu, "Löschen", delegate { DeleteSelection(false); });
            AddMenuItem(menu, "Umbenennen", RenameSelection);
            AddMenuItem(menu, "Neuer Ordner", CreateFolder);
            menu.Items.Add(new ToolStripSeparator());
            AddMenuItem(menu, "Eigenschaften", ShowProperties);
            menu.Opening += delegate
            {
                bool selected = listView.SelectedItems.Count > 0;
                menu.Items[0].Enabled = selected;
                menu.Items[2].Enabled = selected;
                menu.Items[3].Enabled = selected;
                menu.Items[6].Enabled = selected;
                menu.Items[7].Enabled = listView.SelectedItems.Count == 1;
                menu.Items[8].Enabled = true;
                menu.Items[10].Enabled = selected;
                menu.Items[4].Enabled = ClipboardHasFiles();
            };
            return menu;
        }

        private static void AddMenuItem(ContextMenuStrip menu, string text, Action action)
        {
            var item = new ToolStripMenuItem(text);
            item.Click += delegate { action(); };
            menu.Items.Add(item);
        }

        private void TreeMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right)
                return;

            TreeNode node = treeView.GetNodeAt(e.X, e.Y);
            if (node != null)
                treeView.SelectedNode = node;
        }

        private ContextMenuStrip CreateTreeContextMenu()
        {
            var menu = new ContextMenuStrip();
            AddMenuItem(menu, "Öffnen", OpenTreeNode);
            menu.Items.Add(new ToolStripSeparator());
            AddMenuItem(menu, "Ausschneiden", delegate { CopyTreeNode(true); });
            AddMenuItem(menu, "Kopieren", delegate { CopyTreeNode(false); });
            AddMenuItem(menu, "Einfügen", PasteIntoTreeNode);
            menu.Items.Add(new ToolStripSeparator());
            AddMenuItem(menu, "Löschen", DeleteTreeNode);
            AddMenuItem(menu, "Umbenennen", RenameTreeNode);
            AddMenuItem(menu, "Neuer Ordner", CreateTreeFolder);
            menu.Items.Add(new ToolStripSeparator());
            AddMenuItem(menu, "Eigenschaften", ShowTreeProperties);
            menu.Opening += delegate
            {
                contextTreeNode = treeView.SelectedNode;
                bool selected = contextTreeNode != null && contextTreeNode.Tag is string;
                bool drive = selected && contextTreeNode.Parent == null;
                menu.Items[0].Enabled = selected;
                menu.Items[2].Enabled = selected && !drive;
                menu.Items[3].Enabled = selected && !drive;
                menu.Items[4].Enabled = selected && ClipboardHasFiles();
                menu.Items[6].Enabled = selected && !drive;
                menu.Items[7].Enabled = selected && !drive;
                menu.Items[8].Enabled = selected;
                menu.Items[10].Enabled = selected;
            };
            return menu;
        }

        private void OpenTreeNode()
        {
            string path = contextTreeNode == null ? null : contextTreeNode.Tag as string;
            if (!string.IsNullOrEmpty(path))
                NavigateTo(path, true);
        }

        private void CopyTreeNode(bool cut)
        {
            string path = contextTreeNode == null ? null : contextTreeNode.Tag as string;
            if (!string.IsNullOrEmpty(path) && contextTreeNode.Parent != null)
                CopyPathsToClipboard(new[] { path }, cut);
        }

        private void PasteIntoTreeNode()
        {
            string destination = contextTreeNode == null ? null : contextTreeNode.Tag as string;
            PasteFilesInto(destination);
        }

        private void DeleteTreeNode()
        {
            if (contextTreeNode == null || contextTreeNode.Parent == null)
                return;

            string path = contextTreeNode.Tag as string;
            TreeNode node = contextTreeNode;
            if (string.IsNullOrEmpty(path))
                return;

            if (IsSameOrChildPath(currentPath, path))
            {
                string parentPath = Directory.GetParent(path.TrimEnd(Path.DirectorySeparatorChar))?.FullName;
                if (!string.IsNullOrEmpty(parentPath))
                    NavigateTo(parentPath, true);
            }

            if (!ConfirmDelete(path, false))
                return;
            try
            {
                fileSystem.Delete(path, false);
                node.Remove();
                RefreshFolder();
            }
            catch (UnauthorizedAccessException ex)
            {
                ShowFileError(ex);
            }
            catch (IOException ex)
            {
                ShowFileError(ex);
            }
        }

        private void RenameTreeNode()
        {
            if (contextTreeNode != null && contextTreeNode.Parent != null)
                contextTreeNode.BeginEdit();
        }

        private void TreeAfterLabelEdit(object sender, NodeLabelEditEventArgs e)
        {
            if (e.Label == null)
                return;
            string oldPath = e.Node.Tag as string;
            if (string.IsNullOrEmpty(oldPath))
            {
                e.CancelEdit = true;
                return;
            }

            try
            {
                string parentPath = Directory.GetParent(oldPath.TrimEnd(Path.DirectorySeparatorChar)).FullName;
                string newPath = Path.Combine(parentPath, e.Label);
                fileSystem.Rename(oldPath, e.Label);
                UpdateTreeNodePaths(e.Node, oldPath, newPath);
                if (IsSameOrChildPath(currentPath, oldPath) ||
                    string.Equals(Path.GetFullPath(currentPath), Path.GetFullPath(oldPath), StringComparison.OrdinalIgnoreCase))
                {
                    string fullOldPath = Path.GetFullPath(oldPath).TrimEnd(Path.DirectorySeparatorChar);
                    string fullCurrentPath = Path.GetFullPath(currentPath);
                    string relativePath = fullCurrentPath.Length > fullOldPath.Length
                        ? fullCurrentPath.Substring(fullOldPath.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                        : string.Empty;
                    string updatedCurrentPath = relativePath.Length == 0 ? newPath : Path.Combine(newPath, relativePath);
                    NavigateTo(updatedCurrentPath, true);
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                e.CancelEdit = true;
                ShowFileError(ex);
            }
            catch (IOException ex)
            {
                e.CancelEdit = true;
                ShowFileError(ex);
            }
            catch (ArgumentException ex)
            {
                e.CancelEdit = true;
                ShowMessage(ex.Message);
            }
        }

        private static void UpdateTreeNodePaths(TreeNode node, string oldPath, string newPath)
        {
            node.Tag = newPath;
            foreach (TreeNode child in node.Nodes)
            {
                string childPath = child.Tag as string;
                if (!string.IsNullOrEmpty(childPath))
                {
                    string relativePath = childPath.Substring(oldPath.Length).TrimStart(
                        Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    string updatedChildPath = relativePath.Length == 0 ? newPath : Path.Combine(newPath, relativePath);
                    UpdateTreeNodePaths(child, childPath, updatedChildPath);
                }
            }
        }

        private void CreateTreeFolder()
        {
            string parentPath = contextTreeNode == null ? null : contextTreeNode.Tag as string;
            if (string.IsNullOrEmpty(parentPath))
                return;
            try
            {
                string path = fileSystem.CreateNewFolder(parentPath);
                contextTreeNode.Nodes.Clear();
                contextTreeNode.Nodes.Add(new TreeNode("") { Tag = null });
                contextTreeNode.Collapse();
                contextTreeNode.Expand();
                TreeNode created = contextTreeNode.Nodes.Cast<TreeNode>()
                    .FirstOrDefault(node => string.Equals(node.Tag as string, path, StringComparison.OrdinalIgnoreCase));
                if (created != null)
                    created.BeginEdit();
                if (string.Equals(currentPath, parentPath, StringComparison.OrdinalIgnoreCase))
                    RefreshFolder();
            }
            catch (UnauthorizedAccessException ex)
            {
                ShowFileError(ex);
            }
            catch (IOException ex)
            {
                ShowFileError(ex);
            }
        }

        private void ShowTreeProperties()
        {
            string path = contextTreeNode == null ? null : contextTreeNode.Tag as string;
            if (!string.IsNullOrEmpty(path))
                ShowProperties(path);
        }

        private static bool IsSameOrChildPath(string candidate, string parent)
        {
            if (string.IsNullOrEmpty(candidate) || string.IsNullOrEmpty(parent))
                return false;
            string candidatePath = Path.GetFullPath(candidate).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string parentPath = Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return candidatePath.StartsWith(parentPath, StringComparison.OrdinalIgnoreCase);
        }

        private void ListMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right)
                return;
            ListViewItem item = listView.GetItemAt(e.X, e.Y);
            if (item != null && !item.Selected)
            {
                listView.SelectedItems.Clear();
                item.Selected = true;
            }
        }

        private void ListItemDrag(object sender, ItemDragEventArgs e)
        {
            ListViewItem draggedItem = e.Item as ListViewItem;
            if (draggedItem != null && !draggedItem.Selected)
            {
                listView.SelectedItems.Clear();
                draggedItem.Selected = true;
            }
            if (listView.SelectedItems.Count == 0)
                return;

            var files = new System.Collections.Specialized.StringCollection();
            foreach (ListViewItem item in listView.SelectedItems)
            {
                ExplorerEntry entry = item.Tag as ExplorerEntry;
                if (entry != null)
                    files.Add(entry.FullPath);
            }
            if (files.Count == 0)
                return;

            var data = new DataObject();
            data.SetFileDropList(files);
            data.SetData("Preferred DropEffect", false, CreateDropEffectStream(5));
            dragSourceItem = e.Item as ListViewItem;
            internalDropHandled = false;
            try
            {
                DragDropEffects result = listView.DoDragDrop(data, DragDropEffects.Copy | DragDropEffects.Move);
                if (!internalDropHandled && (result & DragDropEffects.Move) == DragDropEffects.Move)
                    RemoveMovedDragSources(files);
            }
            finally
            {
                dragSourceItem = null;
                internalDropHandled = false;
            }
        }

        private static MemoryStream CreateDropEffectStream(int effect)
        {
            var stream = new MemoryStream();
            var writer = new BinaryWriter(stream);
            writer.Write(effect);
            writer.Flush();
            stream.Position = 0;
            return stream;
        }

        private void ListDragEnter(object sender, DragEventArgs e)
        {
            e.Effect = GetFileDropEffect(e);
        }

        private void ListDragOver(object sender, DragEventArgs e)
        {
            e.Effect = GetFileDropEffect(e);
        }

        private void ListDragDrop(object sender, DragEventArgs e)
        {
            Point position = listView.PointToClient(new Point(e.X, e.Y));
            ListViewItem targetItem = listView.GetItemAt(position.X, position.Y);
            ExplorerEntry targetEntry = targetItem == null ? null : targetItem.Tag as ExplorerEntry;
            string destination = targetEntry != null && targetEntry.IsDirectory ? targetEntry.FullPath : currentPath;
            DropFiles(e, destination);
        }

        private void TreeDragEnter(object sender, DragEventArgs e)
        {
            e.Effect = GetFileDropEffect(e);
            UpdateTreeDropTarget(e);
        }

        private void TreeDragOver(object sender, DragEventArgs e)
        {
            e.Effect = GetFileDropEffect(e);
            UpdateTreeDropTarget(e);
        }

        private void UpdateTreeDropTarget(DragEventArgs e)
        {
            TreeNode node = treeView.GetNodeAt(treeView.PointToClient(new Point(e.X, e.Y)));
            if (node == dragTargetNode)
                return;

            ClearTreeDropTarget();
            if (node == null || !(node.Tag is string) || !Directory.Exists((string)node.Tag))
                return;

            dragTargetNode = node;
            dragTargetBackColor = node.BackColor;
            dragTargetForeColor = node.ForeColor;
            node.BackColor = SystemColors.Highlight;
            node.ForeColor = SystemColors.HighlightText;
        }

        private void TreeDragLeave(object sender, EventArgs e)
        {
            ClearTreeDropTarget();
        }

        private void ClearTreeDropTarget()
        {
            if (dragTargetNode == null)
                return;
            dragTargetNode.BackColor = dragTargetBackColor;
            dragTargetNode.ForeColor = dragTargetForeColor;
            dragTargetNode = null;
        }

        private void TreeDragDrop(object sender, DragEventArgs e)
        {
            TreeNode target = dragTargetNode;
            string destination = target == null ? null : target.Tag as string;
            ClearTreeDropTarget();
            DropFiles(e, destination);
        }

        private void DropFiles(DragEventArgs e, string destination)
        {
            if (string.IsNullOrEmpty(destination) || !e.Data.GetDataPresent(DataFormats.FileDrop))
                return;

            string[] paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (paths == null || paths.Length == 0)
                return;

            bool move = e.Effect == DragDropEffects.Move;
            IEnumerable<string> transferPaths = paths;
            if (move)
            {
                string targetPath = Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                transferPaths = paths.Where(path => !string.Equals(
                    Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                    targetPath, StringComparison.OrdinalIgnoreCase));
                if (dragSourceItem != null)
                    transferPaths = transferPaths.Where(path => !string.Equals(
                        Path.GetDirectoryName(Path.GetFullPath(path)).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                        targetPath, StringComparison.OrdinalIgnoreCase));
            }

            try
            {
                string[] filesToTransfer = transferPaths.ToArray();
                if (filesToTransfer.Length > 0)
                    fileSystem.Transfer(filesToTransfer, destination, move);
                if (dragSourceItem != null)
                    internalDropHandled = true;
                e.Effect = move ? DragDropEffects.Move : DragDropEffects.Copy;
                RefreshFolder();
            }
            catch (UnauthorizedAccessException ex)
            {
                e.Effect = DragDropEffects.None;
                RefreshFolder();
                ShowFileError(ex);
            }
            catch (IOException ex)
            {
                e.Effect = DragDropEffects.None;
                RefreshFolder();
                ShowFileError(ex);
            }
            catch (ArgumentException ex)
            {
                e.Effect = DragDropEffects.None;
                RefreshFolder();
                ShowMessage(ex.Message);
            }
        }

        private void RemoveMovedDragSources(System.Collections.Specialized.StringCollection files)
        {
            try
            {
                foreach (string path in files)
                {
                    if (Directory.Exists(path))
                        Directory.Delete(path, true);
                    else if (File.Exists(path))
                        File.Delete(path);
                }
                RefreshFolder();
            }
            catch (UnauthorizedAccessException ex)
            {
                RefreshFolder();
                ShowFileError(ex);
            }
            catch (IOException ex)
            {
                RefreshFolder();
                ShowFileError(ex);
            }
        }

        private static DragDropEffects GetFileDropEffect(DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop))
                return DragDropEffects.None;

            DragDropEffects preferred = (e.KeyState & 8) == 8 ? DragDropEffects.Copy : DragDropEffects.Move;
            if ((e.AllowedEffect & preferred) != 0)
                return preferred;
            if ((e.AllowedEffect & DragDropEffects.Copy) != 0)
                return DragDropEffects.Copy;
            if ((e.AllowedEffect & DragDropEffects.Move) != 0)
                return DragDropEffects.Move;
            return DragDropEffects.None;
        }

        private void ListColumnClick(object sender, ColumnClickEventArgs e)
        {
            if (e.Column == sorter.SortColumn)
                sorter.Order = sorter.Order == SortOrder.Ascending ? SortOrder.Descending : SortOrder.Ascending;
            else
            {
                sorter.SortColumn = e.Column;
                sorter.Order = SortOrder.Ascending;
            }
            listView.Sort();
        }

        private void ListItemActivate(object sender, EventArgs e)
        {
            OpenSelection();
        }

        private void OpenSelection()
        {
            if (listView.SelectedItems.Count == 0)
                return;
            ExplorerEntry entry = listView.SelectedItems[0].Tag as ExplorerEntry;
            if (entry == null)
                return;
            if (entry.IsDirectory)
                NavigateTo(entry.FullPath, true);
            else
            {
                try
                {
                    Process.Start(new ProcessStartInfo(entry.FullPath) { UseShellExecute = true });
                }
                catch (UnauthorizedAccessException ex)
                {
                    ShowFileError(ex);
                }
                catch (IOException ex)
                {
                    ShowFileError(ex);
                }
                catch (Win32Exception ex)
                {
                    ShowMessage(ex.Message);
                }
                catch (InvalidOperationException ex)
                {
                    ShowMessage(ex.Message);
                }
            }
        }

        private void CopySelection(bool cut)
        {
            CopyPathsToClipboard(listView.SelectedItems.Cast<ListViewItem>()
                .Select(item => item.Tag as ExplorerEntry)
                .Where(entry => entry != null)
                .Select(entry => entry.FullPath), cut);
        }

        private void CopyPathsToClipboard(IEnumerable<string> paths, bool cut)
        {
            var files = new System.Collections.Specialized.StringCollection();
            foreach (string path in paths)
                files.Add(path);
            if (files.Count == 0)
                return;
            try
            {
                if (!cut)
                {
                    Clipboard.SetFileDropList(files);
                }
                else
                {
                    var data = new DataObject();
                    data.SetFileDropList(files);
                    data.SetData("Preferred DropEffect", false, CreateDropEffectStream(2));
                    Clipboard.SetDataObject(data, true);
                }
            }
            catch (ExternalException ex)
            {
                ShowMessage("Die Zwischenablage ist momentan nicht verfügbar. " + ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                ShowMessage("Die Zwischenablage konnte nicht gesetzt werden. " + ex.Message);
            }
        }

        private void PasteFiles()
        {
            PasteFilesInto(currentPath);
        }

        private void PasteFilesInto(string destination)
        {
            if (string.IsNullOrEmpty(destination))
                return;
            try
            {
                System.Collections.Specialized.StringCollection files = Clipboard.GetFileDropList();
                if (files == null || files.Count == 0)
                    return;
                bool move = ClipboardIndicatesMove();
                fileSystem.Transfer(files.Cast<string>(), destination, move);
                if (move)
                    Clipboard.Clear();
                RefreshFolder();
            }
            catch (UnauthorizedAccessException ex)
            {
                RefreshFolder();
                ShowFileError(ex);
            }
            catch (IOException ex)
            {
                RefreshFolder();
                ShowFileError(ex);
            }
            catch (ExternalException ex)
            {
                ShowMessage("Die Zwischenablage ist momentan nicht verfügbar. " + ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                RefreshFolder();
                ShowMessage(ex.Message);
            }
            catch (ArgumentException ex)
            {
                RefreshFolder();
                ShowMessage(ex.Message);
            }
        }

        private static bool ClipboardIndicatesMove()
        {
            IDataObject data = Clipboard.GetDataObject();
            if (data == null || !data.GetDataPresent("Preferred DropEffect"))
                return false;
            object value = data.GetData("Preferred DropEffect");
            var stream = value as Stream;
            if (stream == null)
                return false;
            try
            {
                if (stream.CanSeek)
                    stream.Position = 0;
                var reader = new BinaryReader(stream);
                return reader.ReadInt32() == 2;
            }
            catch (IOException)
            {
                return false;
            }
        }

        private bool ClipboardHasFiles()
        {
            try
            {
                System.Collections.Specialized.StringCollection files = Clipboard.GetFileDropList();
                return files != null && files.Count > 0;
            }
            catch (ExternalException)
            {
                return false;
            }
        }

        private void DeleteSelection(bool permanent)
        {
            string[] paths = listView.SelectedItems.Cast<ListViewItem>()
                .Select(item => item.Tag as ExplorerEntry)
                .Where(entry => entry != null)
                .Select(entry => entry.FullPath)
                .ToArray();
            if (paths.Length == 0 || !ConfirmDelete(paths, permanent))
                return;
            try
            {
                foreach (string path in paths)
                    fileSystem.Delete(path, permanent);
                RefreshFolder();
            }
            catch (UnauthorizedAccessException ex)
            {
                RefreshFolder();
                ShowFileError(ex);
            }
            catch (IOException ex)
            {
                RefreshFolder();
                ShowFileError(ex);
            }
            catch (SystemException ex)
            {
                RefreshFolder();
                ShowMessage("Das Element konnte nicht gelöscht werden. " + ex.Message);
            }
        }

        private bool ConfirmDelete(string path, bool permanent)
        {
            string prompt = permanent
                ? "Das Element endgültig löschen?"
                : "Das Element in den Papierkorb verschieben?";
            return MessageBox.Show(this, prompt, "Löschen bestätigen", MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning) == DialogResult.Yes;
        }

        private bool ConfirmDelete(string[] paths, bool permanent)
        {
            string prompt = permanent
                ? "Die ausgewählten Elemente endgültig löschen?"
                : "Die ausgewählten Elemente in den Papierkorb verschieben?";
            return MessageBox.Show(this, prompt, "Löschen bestätigen", MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning) == DialogResult.Yes;
        }

        private void RenameSelection()
        {
            if (listView.SelectedItems.Count == 1)
                listView.SelectedItems[0].BeginEdit();
        }

        private void RenameAfterLabelEdit(object sender, LabelEditEventArgs e)
        {
            if (e.Label == null)
                return;
            ExplorerEntry entry = listView.Items[e.Item].Tag as ExplorerEntry;
            if (entry == null)
                return;
            try
            {
                fileSystem.Rename(entry.FullPath, e.Label);
                BeginInvoke((MethodInvoker)RefreshFolder);
            }
            catch (UnauthorizedAccessException ex)
            {
                e.CancelEdit = true;
                ShowFileError(ex);
            }
            catch (IOException ex)
            {
                e.CancelEdit = true;
                ShowFileError(ex);
            }
            catch (ArgumentException ex)
            {
                e.CancelEdit = true;
                ShowMessage(ex.Message);
            }
        }

        private void CreateFolder()
        {
            if (string.IsNullOrEmpty(currentPath))
                return;
            try
            {
                searchBox.Clear();
                string path = fileSystem.CreateNewFolder(currentPath);
                RefreshFolder();
                ListViewItem item = listView.Items.Cast<ListViewItem>()
                    .FirstOrDefault(candidate => string.Equals(((ExplorerEntry)candidate.Tag).FullPath, path, StringComparison.OrdinalIgnoreCase));
                if (item != null)
                {
                    item.Selected = true;
                    item.BeginEdit();
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                ShowFileError(ex);
            }
            catch (IOException ex)
            {
                ShowFileError(ex);
            }
        }

        private void ShowProperties()
        {
            if (listView.SelectedItems.Count == 0)
                return;
            ExplorerEntry entry = listView.SelectedItems[0].Tag as ExplorerEntry;
            if (entry != null)
                ShowProperties(entry.FullPath);
        }

        private void ShowProperties(string path)
        {
            var info = new ShellExecuteInfo
            {
                Size = Marshal.SizeOf(typeof(ShellExecuteInfo)),
                Mask = 0x0000000C,
                Window = Handle,
                Verb = "properties",
                File = path,
                Show = 1
            };
            if (!ShellExecuteEx(ref info))
                ShowMessage("Der Eigenschaften-Dialog konnte nicht geöffnet werden. Fehlercode: " + Marshal.GetLastWin32Error());
        }

        private void SelectionChanged(object sender, EventArgs e)
        {
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            folderStatus.Text = currentEntries.Count + " Elemente";
            long size = 0;
            int files = 0;
            bool allSizesAvailable = true;
            foreach (ListViewItem item in listView.SelectedItems)
            {
                ExplorerEntry entry = item.Tag as ExplorerEntry;
                if (entry != null && !entry.IsDirectory)
                {
                    size += entry.Size;
                    files++;
                    allSizesAvailable &= entry.SizeAvailable;
                }
            }
            string sizeText = FormatSize(size) + (allSizesAvailable ? string.Empty : " (teilweise unbekannt)");
            selectionStatus.Text = listView.SelectedItems.Count + " ausgewählt (" + files + " Dateien, " + sizeText + ")";
        }

        private static string FormatSize(long size)
        {
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            double value = size;
            int unit = 0;
            while (value >= 1024 && unit < units.Length - 1)
            {
                value /= 1024;
                unit++;
            }
            return unit == 0 ? size + " B" : value.ToString("0.##") + " " + units[unit];
        }

        private static void ShowFileError(Exception exception)
        {
            ShowMessage("Auf den Ordner bzw. die Datei kann nicht zugegriffen werden. " + exception.Message);
        }

        private static void ShowMessage(string message)
        {
            MessageBox.Show(message, "Explorer", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}

using System.Collections;
using System.Windows.Forms;

namespace Windows_Explorer
{
    internal sealed class ListViewColumnSorter : IComparer
    {
        public int SortColumn { get; set; }
        public SortOrder Order { get; set; } = SortOrder.Ascending;

        public int Compare(object x, object y)
        {
            var first = (ListViewItem)x;
            var second = (ListViewItem)y;
            var firstEntry = first.Tag as ExplorerEntry;
            var secondEntry = second.Tag as ExplorerEntry;
            if (firstEntry != null && secondEntry != null && firstEntry.IsDirectory != secondEntry.IsDirectory)
                return firstEntry.IsDirectory ? -1 : 1;

            int result;
            if (firstEntry != null && secondEntry != null)
            {
                switch (SortColumn)
                {
                    case 1:
                        result = firstEntry.Modified.CompareTo(secondEntry.Modified);
                        break;
                    case 2:
                        result = string.Compare(firstEntry.Type, secondEntry.Type, true);
                        break;
                    case 3:
                        result = firstEntry.Size.CompareTo(secondEntry.Size);
                        break;
                    default:
                        result = string.Compare(firstEntry.Name, secondEntry.Name, true);
                        break;
                }
            }
            else
            {
                result = string.Compare(first.Text, second.Text, true);
            }
            return Order == SortOrder.Descending ? -result : result;
        }
    }
}

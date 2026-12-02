using System.Collections.ObjectModel;
using Iplik.App.Infrastructure;
using Iplik.Core.Text;
using Iplik.Core.Vault;

namespace Iplik.App.ViewModels;

/// <summary>Kasa ağacında klasör veya not.</summary>
public sealed class TreeNode : ObservableObject
{
    private bool _isExpanded;
    private bool _isSelected;

    public TreeNode(string name, string path, bool isFolder)
    {
        Name = name;
        Path = path;
        IsFolder = isFolder;
    }

    public string Name { get; }

    /// <summary>Not için ".md" dahil yol; klasör için klasör yolu.</summary>
    public string Path { get; }

    public bool IsFolder { get; }

    public ObservableCollection<TreeNode> Children { get; } = new();

    public bool IsExpanded
    {
        get => _isExpanded;
        set => Set(ref _isExpanded, value);
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }

    /// <summary>
    /// Not yollarından ağaç kurar. Klasörler önce, sonra notlar; Türkçe harf duyarsız alfabetik.
    /// <paramref name="expanded"/> içindeki klasörler açık gelir.
    /// </summary>
    public static IReadOnlyList<TreeNode> Build(IEnumerable<string> notePaths, ISet<string>? expanded = null)
    {
        var root = new TreeNode(string.Empty, string.Empty, true);
        var folders = new Dictionary<string, TreeNode>(StringComparer.OrdinalIgnoreCase) { [string.Empty] = root };

        TreeNode Folder(string path)
        {
            if (folders.TryGetValue(path, out var existing))
            {
                return existing;
            }

            string parentPath = VaultPath.FolderOf(path);
            var parent = Folder(parentPath);
            string name = parentPath.Length == 0 ? path : path[(parentPath.Length + 1)..];
            var node = new TreeNode(name, path, true) { IsExpanded = expanded?.Contains(path) ?? false };
            parent.Children.Add(node);
            folders[path] = node;
            return node;
        }

        foreach (string p in notePaths)
        {
            var parent = Folder(VaultPath.FolderOf(p));
            parent.Children.Add(new TreeNode(VaultPath.NameOf(p), p, false));
        }

        Sort(root);
        return root.Children.ToList();
    }

    private static void Sort(TreeNode node)
    {
        var sorted = node.Children
            .OrderBy(c => c.IsFolder ? 0 : 1)
            .ThenBy(c => TurkishText.Fold(c.Name), StringComparer.Ordinal)
            .ThenBy(c => c.Name, StringComparer.Ordinal)
            .ToList();
        node.Children.Clear();
        foreach (var c in sorted)
        {
            node.Children.Add(c);
            if (c.IsFolder)
            {
                Sort(c);
            }
        }
    }

    /// <summary>Ağaçtaki açık klasör yolları (yeniden kurulumda korunur).</summary>
    public static HashSet<string> ExpandedPaths(IEnumerable<TreeNode> roots)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Walk(TreeNode n)
        {
            if (n.IsFolder && n.IsExpanded)
            {
                set.Add(n.Path);
            }

            foreach (var c in n.Children)
            {
                Walk(c);
            }
        }

        foreach (var r in roots)
        {
            Walk(r);
        }

        return set;
    }
}

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using StorageCleaner.Core.Models;
using StorageCleaner.Core.Services;

namespace StorageCleaner.App.Controls
{
    public sealed class TreemapControl : Canvas
    {
        public static readonly DependencyProperty RootNodeProperty = DependencyProperty.Register(
            "RootNode",
            typeof(FolderNode),
            typeof(TreemapControl),
            new FrameworkPropertyMetadata(null, OnRootNodeChanged));

        public event Action<FolderNode> FolderActivated;
        public event Action<string> OpenFolderRequested;

        private sealed class TreemapItem
        {
            public string Name;
            public string FullPath;
            public long SizeBytes;
            public bool IsFolder;
            public FolderNode Folder;
            public ScannedFileItem File;
            public Brush FillBrush;
            public string TooltipText;
        }

        public TreemapControl()
        {
            ClipToBounds = true;
            Background = Brushes.White;
            SizeChanged += delegate { RebuildLayout(); };
        }

        public FolderNode RootNode
        {
            get { return (FolderNode)GetValue(RootNodeProperty); }
            set { SetValue(RootNodeProperty, value); }
        }

        private static void OnRootNodeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            TreemapControl ctrl = d as TreemapControl;
            if (ctrl != null)
            {
                ctrl.RebuildLayout();
            }
        }

        public void RebuildLayout()
        {
            Children.Clear();
            FolderNode root = RootNode;
            double width = ActualWidth;
            double height = ActualHeight;

            if (root == null || width < 10 || height < 10)
            {
                return;
            }

            List<TreemapItem> raw = CollectItems(root);
            if (raw.Count == 0)
            {
                TextBlock emptyText = new TextBlock
                {
                    Text = "This folder is empty.",
                    Foreground = Brushes.Gray,
                    FontSize = 13
                };
                SetLeft(emptyText, 16);
                SetTop(emptyText, 16);
                Children.Add(emptyText);
                return;
            }

            // Cap visible tiles to keep layout responsive and readable; group tail into "Other smaller items".
            const int MaxTiles = 70;
            List<TreemapItem> items;
            if (raw.Count > MaxTiles)
            {
                items = new List<TreemapItem>(MaxTiles + 1);
                for (int i = 0; i < MaxTiles; i++)
                {
                    items.Add(raw[i]);
                }
                long tailBytes = 0L;
                for (int i = MaxTiles; i < raw.Count; i++)
                {
                    tailBytes += raw[i].SizeBytes;
                }
                if (tailBytes > 0)
                {
                    items.Add(new TreemapItem
                    {
                        Name = string.Format("Other ({0:N0} items)", raw.Count - MaxTiles),
                        FullPath = root.FullPath,
                        SizeBytes = tailBytes,
                        IsFolder = false,
                        FillBrush = CreateFrozenBrush(148, 163, 184),
                        TooltipText = string.Format("{0:N0} smaller items totaling {1}", raw.Count - MaxTiles, PathHelper.FormatBytes(tailBytes))
                    });
                }
            }
            else
            {
                items = raw;
            }

            double totalBytes = 0.0;
            for (int i = 0; i < items.Count; i++)
            {
                totalBytes += items[i].SizeBytes;
            }
            if (totalBytes <= 0) return;

            double totalArea = width * height;
            double[] areas = new double[items.Count];
            for (int i = 0; i < items.Count; i++)
            {
                areas[i] = ((double)items[i].SizeBytes / totalBytes) * totalArea;
            }

            Squarify(items, areas, 0, items.Count, new Rect(0, 0, width, height));
        }

        private List<TreemapItem> CollectItems(FolderNode root)
        {
            List<TreemapItem> items = new List<TreemapItem>();

            for (int i = 0; i < root.SubFolders.Count; i++)
            {
                FolderNode sub = root.SubFolders[i];
                if (sub.RecursiveSizeBytes <= 0) continue;
                items.Add(new TreemapItem
                {
                    Name = sub.Name,
                    FullPath = sub.FullPath,
                    SizeBytes = sub.RecursiveSizeBytes,
                    IsFolder = true,
                    Folder = sub,
                    FillBrush = GetFolderBrush(sub, i),
                    TooltipText = string.Format("Folder: {0}\nSize: {1}\nFiles: {2:N0}\nClick to drill down",
                        sub.FullPath, PathHelper.FormatBytes(sub.RecursiveSizeBytes), sub.TotalFileCount)
                });
            }

            for (int i = 0; i < root.Files.Count; i++)
            {
                ScannedFileItem f = root.Files[i];
                if (f.SizeBytes <= 0) continue;
                items.Add(new TreemapItem
                {
                    Name = f.Name,
                    FullPath = f.FullPath,
                    SizeBytes = f.SizeBytes,
                    IsFolder = false,
                    File = f,
                    FillBrush = GetFileBrush(f.Category),
                    TooltipText = string.Format("File: {0}\nSize: {1}\nCategory: {2} ({3})",
                        f.FullPath, PathHelper.FormatBytes(f.SizeBytes), ClassificationEngine.GetCategoryDisplayName(f.Category), f.Safety)
                });
            }

            items.Sort(delegate(TreemapItem a, TreemapItem b)
            {
                return b.SizeBytes.CompareTo(a.SizeBytes);
            });
            return items;
        }

        private void Squarify(List<TreemapItem> items, double[] areas, int start, int count, Rect bounds)
        {
            if (count <= 0 || bounds.Width < 1 || bounds.Height < 1) return;

            if (count == 1)
            {
                RenderTile(items[start], bounds);
                return;
            }

            double shortSide = Math.Min(bounds.Width, bounds.Height);
            int rowCount = 1;
            double rowArea = areas[start];
            double bestWorst = WorstAspectRatio(areas, start, 1, rowArea, shortSide);

            while (start + rowCount < start + count)
            {
                double nextArea = rowArea + areas[start + rowCount];
                double candidateWorst = WorstAspectRatio(areas, start, rowCount + 1, nextArea, shortSide);
                if (candidateWorst <= bestWorst)
                {
                    rowArea = nextArea;
                    bestWorst = candidateWorst;
                    rowCount++;
                }
                else
                {
                    break;
                }
            }

            // Lay out the chosen row along the shorter side of bounds.
            bool horizontalRow = bounds.Width >= bounds.Height;
            Rect remaining;

            if (horizontalRow)
            {
                double stripWidth = rowArea / bounds.Height;
                double y = bounds.Top;
                for (int i = 0; i < rowCount; i++)
                {
                    double tileHeight = areas[start + i] / stripWidth;
                    RenderTile(items[start + i], new Rect(bounds.Left, y, stripWidth, tileHeight));
                    y += tileHeight;
                }
                remaining = new Rect(bounds.Left + stripWidth, bounds.Top, Math.Max(0, bounds.Width - stripWidth), bounds.Height);
            }
            else
            {
                double stripHeight = rowArea / bounds.Width;
                double x = bounds.Left;
                for (int i = 0; i < rowCount; i++)
                {
                    double tileWidth = areas[start + i] / stripHeight;
                    RenderTile(items[start + i], new Rect(x, bounds.Top, tileWidth, stripHeight));
                    x += tileWidth;
                }
                remaining = new Rect(bounds.Left, bounds.Top + stripHeight, bounds.Width, Math.Max(0, bounds.Height - stripHeight));
            }

            Squarify(items, areas, start + rowCount, count - rowCount, remaining);
        }

        private static double WorstAspectRatio(double[] areas, int start, int count, double totalRowArea, double sideLength)
        {
            double maxA = 0.0;
            double minA = double.MaxValue;
            for (int i = 0; i < count; i++)
            {
                double a = areas[start + i];
                if (a > maxA) maxA = a;
                if (a < minA) minA = a;
            }
            if (minA <= 0 || totalRowArea <= 0 || sideLength <= 0) return double.MaxValue;

            double s2 = sideLength * sideLength;
            double r2 = totalRowArea * totalRowArea;
            return Math.Max((s2 * maxA) / r2, r2 / (s2 * minA));
        }

        private void RenderTile(TreemapItem item, Rect rect)
        {
            if (rect.Width < 2 || rect.Height < 2) return;

            Border tile = new Border
            {
                Width = rect.Width,
                Height = rect.Height,
                Background = item.FillBrush,
                BorderBrush = Brushes.White,
                BorderThickness = new Thickness(1),
                ToolTip = item.TooltipText,
                Cursor = item.IsFolder ? Cursors.Hand : Cursors.Arrow
            };

            if (rect.Width >= 68 && rect.Height >= 34)
            {
                StackPanel labelPanel = new StackPanel
                {
                    Margin = new Thickness(5, 3, 5, 3),
                    VerticalAlignment = VerticalAlignment.Top
                };
                labelPanel.Children.Add(new TextBlock
                {
                    Text = item.IsFolder ? ("[DIR] " + item.Name) : item.Name,
                    Foreground = Brushes.White,
                    FontWeight = FontWeights.SemiBold,
                    FontSize = 11.5,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                labelPanel.Children.Add(new TextBlock
                {
                    Text = PathHelper.FormatBytes(item.SizeBytes),
                    Foreground = CreateFrozenBrush(241, 245, 249),
                    FontSize = 10.5
                });
                tile.Child = labelPanel;
            }

            if (item.IsFolder && item.Folder != null)
            {
                FolderNode target = item.Folder;
                tile.MouseLeftButtonUp += delegate
                {
                    Action<FolderNode> handler = FolderActivated;
                    if (handler != null) handler(target);
                };
            }

            if (!string.IsNullOrEmpty(item.FullPath))
            {
                ContextMenu menu = new ContextMenu();
                string targetPath = item.FullPath;

                MenuItem openMenuItem = new MenuItem
                {
                    Header = item.IsFolder ? "Open Folder in Explorer" : "Open Containing Folder in Explorer"
                };
                openMenuItem.Click += delegate
                {
                    Action<string> handler = OpenFolderRequested;
                    if (handler != null) handler(targetPath);
                };
                menu.Items.Add(openMenuItem);

                if (item.IsFolder && item.Folder != null)
                {
                    FolderNode drillTarget = item.Folder;
                    MenuItem drillMenuItem = new MenuItem
                    {
                        Header = "Drill Down into Folder"
                    };
                    drillMenuItem.Click += delegate
                    {
                        Action<FolderNode> handler = FolderActivated;
                        if (handler != null) handler(drillTarget);
                    };
                    menu.Items.Add(drillMenuItem);
                }

                tile.ContextMenu = menu;
            }

            tile.MouseEnter += delegate { tile.Opacity = 0.85; };
            tile.MouseLeave += delegate { tile.Opacity = 1.0; };

            SetLeft(tile, rect.Left);
            SetTop(tile, rect.Top);
            Children.Add(tile);
        }

        private static Brush GetFolderBrush(FolderNode folder, int index)
        {
            if (folder.Safety == SafetyLevel.Protected)
            {
                return CreateFrozenBrush(196, 43, 28);
            }
            int palette = index % 4;
            switch (palette)
            {
                case 0: return CreateFrozenBrush(0, 103, 192);
                case 1: return CreateFrozenBrush(15, 108, 189);
                case 2: return CreateFrozenBrush(79, 107, 237);
                default: return CreateFrozenBrush(3, 131, 135);
            }
        }

        private static Brush GetFileBrush(FileCategory category)
        {
            switch (category)
            {
                case FileCategory.Temporary: return CreateFrozenBrush(157, 93, 0);
                case FileCategory.Cache: return CreateFrozenBrush(0, 120, 212);
                case FileCategory.Logs: return CreateFrozenBrush(135, 100, 184);
                case FileCategory.Downloads: return CreateFrozenBrush(43, 136, 216);
                case FileCategory.System: return CreateFrozenBrush(196, 43, 28);
                case FileCategory.Application: return CreateFrozenBrush(92, 92, 92);
                case FileCategory.UserData: return CreateFrozenBrush(15, 123, 15);
                default: return CreateFrozenBrush(122, 122, 122);
            }
        }

        private static SolidColorBrush CreateFrozenBrush(byte r, byte g, byte b)
        {
            SolidColorBrush bsh = new SolidColorBrush(Color.FromRgb(r, g, b));
            bsh.Freeze();
            return bsh;
        }
    }
}

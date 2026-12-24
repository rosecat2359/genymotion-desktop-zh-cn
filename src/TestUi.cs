// Exercises the production WPF view without showing it or invoking file operations.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GmZh
{
    internal static class TestUi
    {
        static readonly Size Viewport = new Size(660, 480);
        const string NormalPath = @"D:\Genymotion";
        static readonly string LongPath = @"D:\开发环境\" +
            string.Concat(Enumerable.Repeat(@"Android SDK 与模拟器\团队共享工具\", 6)) + "Genymotion";
        static string previewDir, scenario;
        static int previews;

        static void Assert(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(scenario + " - " + reason);
        }

        static T Control<T>(Window view, string name) where T : FrameworkElement
        {
            T element = view.FindName(name) as T;
            Assert(element != null, "Missing " + name + " (" + typeof(T).Name + ")");
            return element;
        }

        static IEnumerable<TextBlock> Labels(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); ++i)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                UIElement element = child as UIElement;
                if (element != null && (element.Visibility != Visibility.Visible || element.Opacity == 0)) continue;
                TextBlock text = child as TextBlock;
                if (text != null) yield return text;
                else foreach (TextBlock label in Labels(child)) yield return label;
            }
        }

        static Rect Bounds(FrameworkElement element, FrameworkElement root)
        {
            Rect box = element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));
            Assert(box.Width > 0 && box.Height > 0, element.Name + " has no usable area");
            Rect available = new Rect(Viewport);
            for (Visual v = element; v != null; v = VisualTreeHelper.GetParent(v) as Visual)
            {
                UIElement ui = v as UIElement;
                if (ui != null) Assert(ui.Visibility == Visibility.Visible && ui.Opacity > 0, element.Name + " hidden");
                Geometry clip = VisualTreeHelper.GetClip(v);
                if (clip != null) available.Intersect(v == root ? clip.Bounds : v.TransformToAncestor(root).TransformBounds(clip.Bounds));
                if (v == root) break;
            }
            available.Inflate(1, 1); // Permit fractional layout rounding at 120 and 144 DPI.
            Assert(available.Contains(box), element.Name + " clipped at " + box + " within " + available);
            return box;
        }

        // Measure a second copy without height constraints or ellipsis. The original
        // DesiredSize can have already been limited by the available layout slot.
        static void CheckText(TextBlock text, bool expectEllipsis)
        {
            var probe = new TextBlock {
                Text = text.Text, FontFamily = text.FontFamily, FontSize = text.FontSize,
                FontStyle = text.FontStyle, FontWeight = text.FontWeight, FontStretch = text.FontStretch,
                LineHeight = text.LineHeight, LineStackingStrategy = text.LineStackingStrategy,
                Padding = text.Padding, Language = text.Language, TextWrapping = text.TextWrapping,
                UseLayoutRounding = text.UseLayoutRounding
            };
            VisualTreeHelper.SetRootDpi(probe, VisualTreeHelper.GetDpi(text));
            TextOptions.SetTextFormattingMode(probe, TextOptions.GetTextFormattingMode(text));
            double width = text.TextWrapping == TextWrapping.NoWrap ? double.PositiveInfinity : text.ActualWidth;
            probe.Measure(new Size(width, double.PositiveInfinity));
            Assert(probe.DesiredSize.Height <= text.ActualHeight + 1, "Text clipped vertically: " + text.Text);
            bool overflows = probe.DesiredSize.Width > text.ActualWidth + 1;
            Assert(overflows == expectEllipsis, "Unexpected text fit: " + text.Text + " in " + text.RenderSize);
        }

        static void CheckLayout(Window view, FrameworkElement root, Status state, string path, string action)
        {
            Button primary = Control<Button>(view, "Primary");
            Button browse = Control<Button>(view, "Browse");
            TextBlock label = Control<TextBlock>(view, "ActionLabel");
            TextBlock headline = Control<TextBlock>(view, "Headline");
            TextBlock detail = Control<TextBlock>(view, "Detail");
            TextBlock version = Control<TextBlock>(view, "VersionLabel");
            TextBlock location = Control<TextBlock>(view, "PathLabel");
            FrameworkElement art = Control<FrameworkElement>(view, "Illustration");
            Assert(headline.Text == state.Title && detail.Text == state.Detail, "Stale status or guidance");
            Assert(primary.IsAncestorOf(label) && label.Text == action, "Expected action " + action + ", got " + label.Text);
            Assert(primary.ActualWidth > 100, "Primary action too narrow");
            foreach (Button button in new[] { primary, browse })
            {
                Assert(button.IsEnabled && button.IsHitTestVisible && button.Focusable && button.IsTabStop,
                    button.Name + " inaccessible by mouse or keyboard");
                Rect buttonBox = Bounds(button, root);
                buttonBox.Inflate(1, 1);
                Assert(Labels(button).Any(t => !string.IsNullOrWhiteSpace(t.Text)), button.Name + " missing caption");
                foreach (TextBlock caption in Labels(button))
                    Assert(buttonBox.Contains(Bounds(caption, root)), button.Name + " caption outside button");
            }
            var parts = new List<FrameworkElement> { headline, detail, location, primary, browse, art };
            if (!string.IsNullOrEmpty(state.Version))
            {
                Assert(version.Text.Contains(state.Version), "Wrong displayed version");
                parts.Add(version);
            }
            else Assert(!version.Text.Contains("3.12.0"), "Missing installation still shows previous version");
            if (string.IsNullOrEmpty(path))
                Assert(!location.Text.Contains(NormalPath), "Previous installation path still shown");
            else Assert(location.Text == path, "Selected path was not displayed");
            if (path == LongPath)
            {
                Assert(location.Focusable && System.Windows.Input.KeyboardNavigation.GetIsTabStop(location),
                    "Tab should expose the full installation path");
                ToolTip tip = location.ToolTip as ToolTip;
                object content = tip == null ? location.ToolTip : tip.Content;
                string full = content is TextBlock ? ((TextBlock)content).Text : content as string;
                Assert(location.TextTrimming != TextTrimming.None && full == path && ToolTipService.GetIsEnabled(location),
                    "Long path must be shortened visually with a complete tooltip");
            }
            foreach (FrameworkElement part in parts)
            {
                Rect rect = Bounds(part, root);
                foreach (FrameworkElement other in parts.TakeWhile(p => p != part))
                {
                    Rect overlap = Rect.Intersect(rect, Bounds(other, root));
                    Assert(overlap.Width <= 1 || overlap.Height <= 1, part.Name + " overlaps " + other.Name + " " + overlap);
                }
            }
            foreach (TextBlock text in Labels(root))
            {
                if (art.IsAncestorOf(text) || string.IsNullOrWhiteSpace(text.Text)) continue;
                Bounds(text, root);
                CheckText(text, text == location && path == LongPath);
            }
        }

        static void Preview(FrameworkElement root, int percent)
        {
            int width = (int)Viewport.Width * percent / 100, height = (int)Viewport.Height * percent / 100;
            double dpi = 96.0 * percent / 100;
            var image = new RenderTargetBitmap(width, height, dpi, dpi, PixelFormats.Pbgra32);
            image.Render(root);
            int[] pixels = new int[width * height];
            image.CopyPixels(pixels, width * 4, 0);
            Assert(pixels.Any(pixel => pixel != pixels[0]), "Blank preview");
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            string file = Path.Combine(previewDir, scenario + ".png");
            using (FileStream output = File.Create(file)) encoder.Save(output);
            using (FileStream input = File.OpenRead(file))
            {
                var saved = BitmapFrame.Create(input, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                Assert(saved.PixelWidth == width && saved.PixelHeight == height &&
                    Math.Abs(saved.DpiX - dpi) < 0.1 && Math.Abs(saved.DpiY - dpi) < 0.1, "Wrong preview size or DPI");
            }
            ++previews;
        }

        static void ShowCase(Shell shell, int percent, Mode mode, string title, string detail, string action, string path)
        {
            scenario = (path == LongPath ? "LongPath" : mode.ToString()) + "-" + percent;
            Status state = new Status { Mode = mode, Title = title, Detail = detail, Version = mode == Mode.Missing ? "" : "3.12.0" };
            shell.Present(state, path);
            FrameworkElement root = (FrameworkElement)shell.View.Content;
            root.Measure(Viewport);
            root.Arrange(new Rect(Viewport));
            root.UpdateLayout();
            Assert(!shell.View.IsVisible && root.RenderSize == Viewport, "Unexpected window or content size " + root.RenderSize);
            Assert(VisualTreeHelper.GetDpi(Control<Button>(shell.View, "Primary")).DpiScaleX == percent / 100.0,
                "DPI did not reach controls");
            Preview(root, percent);
            CheckLayout(shell.View, root, state, path, action);
        }

        static void RunScale(int percent)
        {
            // Reuse the same view to catch stale text, version, path and button state.
            Shell shell = new Shell();
            Visual root = (Visual)shell.View.Content;
            while (VisualTreeHelper.GetParent(root) is Visual) root = (Visual)VisualTreeHelper.GetParent(root);
            VisualTreeHelper.SetRootDpi(root, new DpiScale(percent / 100.0, percent / 100.0));
            ShowCase(shell, percent, Mode.Ready, "可以安装简体中文",
                "已检测到兼容版本，点击下方按钮即可安装语言包。", "一键汉化", NormalPath);
            ShowCase(shell, percent, Mode.Installed, "已安装简体中文",
                "重新打开 Genymotion 后生效。你可以随时恢复原状。", "恢复原状", NormalPath);
            ShowCase(shell, percent, Mode.Running, "请先退出 Genymotion",
                "请退出 Genymotion 和正在运行的模拟器，然后重新检测。", "重新检测", NormalPath);
            ShowCase(shell, percent, Mode.Missing, "选择安装目录",
                "未找到 Genymotion，请选择包含 genymotion.exe 的安装目录。", "选择目录", "");
            ShowCase(shell, percent, Mode.Blocked, "无法安装简体中文",
                "发现已有的 launchpad_zh_cn.qm。请先备份并移走该文件，然后重新检测。", "重新检测", NormalPath);
            ShowCase(shell, percent, Mode.Partial, "发现未完成的操作",
                "请先恢复原状，再重新安装简体中文语言包。", "恢复原状", NormalPath);
            ShowCase(shell, percent, Mode.Ready, "已恢复原状",
                "下次启动 Genymotion 时将使用原有语言。", "一键汉化", LongPath);
        }

        [STAThread]
        public static int Main()
        {
            try
            {
                DirectoryInfo here = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
                DirectoryInfo build = here;
                while (build != null && !build.Name.Equals("build", StringComparison.OrdinalIgnoreCase)) build = build.Parent;
                previewDir = Path.Combine(build == null ? Path.Combine(here.FullName, "build") : build.FullName, "previews");
                Directory.CreateDirectory(previewDir);
                foreach (int percent in new[] { 100, 125, 150 }) RunScale(percent);
                Console.WriteLine("UI passed. {0} offscreen WPF previews in {1}", previews, previewDir);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("UI test failed ({0}): {1}", scenario, ex);
                return 1;
            }
        }
    }
}

using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ACTU
{
    public partial class MainWindow
    {
        private Button DashboardToolsTab, DashboardHelpTab;
        private StackPanel dashboardModels;

        private sealed class DashboardTool
        {
            public readonly string Code, Title, Description, Icon;
            public DashboardTool(string code, string title, string description, string icon)
            {
                Code = code; Title = title; Description = description; Icon = icon;
            }
        }

        private static readonly DashboardTool[] DashboardTools = {
            new DashboardTool("01", "AI Builder", "Train a model or fine-tune one.", "chip"),
            new DashboardTool("02", "Knowledge Scraper", "Collect research and public datasets.", "books"),
            new DashboardTool("03", "AI Chat", "Chat with local models and files.", "chat"),
            new DashboardTool("13", "Agent Crew", "Assign roles to models on a shared task.", "crew"),
            new DashboardTool("12", "Local API", "Connect local apps.", "api"),
            new DashboardTool("08", "Test Lab", "Check model replies.", "flask"),
            new DashboardTool("05", "A/B Arena", "Compare two models.", "compare"),
            new DashboardTool("10", "GPU Unlock", "NVIDIA diagnostics.", "chip"),
            new DashboardTool("benchmark", "Benchmark", "Measure GPU speed.", "meter"),
            new DashboardTool("09", "Hardware", "PC specs and setup.", "pc"),
            new DashboardTool("04", "Dataset Studio", "Review, edit, or export verified training pairs.", "books"),
            new DashboardTool("14", "Toolbox", "Inspect GGUF files, estimate token and VRAM needs, and take notes.", "more"),
        };

        private static readonly ControlTemplate DashboardButtonTemplate = (ControlTemplate)XamlReader.Parse(
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
            "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type Button}'>" +
            "<Border x:Name='frame' Background='{TemplateBinding Background}' BorderBrush='Transparent' " +
            "BorderThickness='1' CornerRadius='8' Padding='{TemplateBinding Padding}'>" +
            "<ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center' /></Border>" +
            "<ControlTemplate.Triggers>" +
            "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='frame' Property='BorderBrush' Value='{DynamicResource LineStrongBrush}'/></Trigger>" +
            "<Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='frame' Property='BorderBrush' Value='{DynamicResource SignalBrush}'/></Trigger>" +
            "<Trigger Property='IsEnabled' Value='False'><Setter TargetName='frame' Property='Opacity' Value='0.55'/></Trigger>" +
            "</ControlTemplate.Triggers></ControlTemplate>");

        private static Button DashboardButton(object content, Action action, bool accent)
        {
            var button = new Button
            {
                Content = content, Template = DashboardButtonTemplate, FontSize = 15,
                FontWeight = FontWeights.SemiBold, Padding = new Thickness(13, 8, 13, 8),
                Cursor = System.Windows.Input.Cursors.Hand, VerticalAlignment = VerticalAlignment.Center
            };
            if (accent)
            {
                button.Background = new SolidColorBrush(Color.FromRgb(165, 63, 20));
                button.Foreground = Brushes.White;
            }
            else
            {
                button.Background = Brushes.Transparent;
                button.SetResourceReference(Control.ForegroundProperty, "InkBrush");
            }
            button.Click += delegate { action(); };
            return button;
        }

        private static TextBlock DashboardText(string value, double size, string ink, bool strong, Thickness margin)
        {
            var text = new TextBlock { Text = value, FontSize = size, TextWrapping = TextWrapping.Wrap,
                FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal, Margin = margin };
            text.SetResourceReference(TextBlock.ForegroundProperty, ink);
            return text;
        }

        private static FrameworkElement BrandMark(double size)
        {
            var original = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M1,1 H13 V3.5 H13 V13 H10.4 V8.8 H3.6 V13 H1 Z M3.6,3.5 V6.5 H10.4 V3.5 Z"),
                Fill = new SolidColorBrush(Color.FromRgb(224, 79, 22)), Width = size * .58, Height = size * .58, Stretch = Stretch.Uniform
            };
            return new Border { Width = size, Height = size, Background = new SolidColorBrush(Color.FromRgb(12, 12, 11)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(62, 62, 56)), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3), Child = original };
        }

        private static FrameworkElement DashboardIcon(string key, int size, string brush)
        {
            string drawing;
            switch (key)
            {
                case "home": drawing = "M3,10 L12,3 21,10 V21 H3 Z M9,21 V13 H15 V21"; break;
                case "06": drawing = "M20,10 A7,7 0 1 1 6,10 A7,7 0 1 1 20,10 M18,16 L23,21"; break;
                case "11": drawing = "M9,2 H15 L16,5 19,6 22,5 23,10 21,12 22,16 20,20 17,19 15,22 H9 L7,19 4,20 2,16 3,12 1,10 2,5 5,6 8,5 Z M16,12 A4,4 0 1 1 8,12 A4,4 0 1 1 16,12"; break;
                case "models": drawing = "M12,2 L21,7 V17 L12,22 3,17 V7 Z M3,7 L12,12 21,7 M12,12 V22"; break;
                case "07": case "books": drawing = "M3,4 H9 V21 H3 Z M9,7 H15 V21 H9 M16,6 L20,5 23,19 19,20 Z"; break;
                case "chat": drawing = "M3,4 H21 V16 H10 L5,21 V16 H3 Z M7,9 H17 M7,12 H14"; break;
                case "crew": drawing = "M15,11 A3,3 0 1 1 9,11 A3,3 0 1 1 15,11 M6,22 V19 A6,4 0 0 1 18,19 V22 M6,13 A3,3 0 1 1 6,7 M18,7 A3,3 0 1 1 18,13 M2,20 V17 L5,15 M22,20 V17 L19,15"; break;
                case "chip": drawing = "M5,5 H19 V19 H5 Z M9,9 H15 V15 H9 Z M8,1 V5 M16,1 V5 M8,19 V23 M16,19 V23 M1,8 H5 M1,16 H5 M19,8 H23 M19,16 H23"; break;
                case "api": drawing = "M8,5 L2,12 8,19 M16,5 L22,12 16,19 M14,4 L10,20"; break;
                case "flask": drawing = "M9,2 H15 M10,2 V9 L3,20 Q2,22 5,22 H19 Q22,22 21,20 L14,9 V2 M7,15 H17"; break;
                case "compare": drawing = "M3,4 H10 V20 H3 Z M14,4 H21 V20 H14 Z M5,9 H8 M16,13 H19"; break;
                case "meter": drawing = "M3,20 V13 A9,9 0 0 1 21,13 V20 Z M12,15 L17,9 M6,14 H7 M12,7 V8"; break;
                case "pc": drawing = "M3,4 H21 V17 H3 Z M8,22 H16 M12,17 V22 M17,13 H18"; break;
                default: drawing = "M5,11 A1,1 0 1 1 5,13 A1,1 0 1 1 5,11 M12,11 A1,1 0 1 1 12,13 A1,1 0 1 1 12,11 M19,11 A1,1 0 1 1 19,13 A1,1 0 1 1 19,11"; break;
            }
            var icon = new System.Windows.Shapes.Path {
                Width = size, Height = size, Data = Geometry.Parse(drawing), Stretch = Stretch.Uniform,
                StrokeThickness = size <= 24 ? 1.7 : 2.8, StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            icon.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, brush);
            return icon;
        }

        private static ImageSource LoadDashboardArtwork(string code)
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ACTU.Cover." + code + ".jpg"))
            {
                if (stream == null) return null;
                var artwork = new BitmapImage();
                artwork.BeginInit();
                artwork.CacheOption = BitmapCacheOption.OnLoad;
                artwork.StreamSource = stream;
                artwork.EndInit();
                artwork.Freeze();
                return artwork;
            }
        }

        private static string DashboardPageTitle(string code, string fallback)
        {
            switch (code)
            {
                case "home": case "models": case "more": case "help": return "";
                case "06": return "Browse models";
                case "07": return "Knowledge";
                case "11": return "Settings & updates";
            }
            foreach (DashboardTool tool in DashboardTools)
                if (tool.Code == code) return tool.Title;
            return fallback;
        }

        private void OpenDashboardTool(DashboardTool tool)
        {
            if (tool.Code == "benchmark")
            {
                SwitchModule("09", "Hardware");
                RunTensorBenchmarkInto(hLogBox);
            }
            else SwitchModule(tool.Code, tool.Title);
        }

        private Button DashboardCard(DashboardTool tool, bool featured, List<Border> covers)
        {
            var stack = new StackPanel();
            var picture = new Border { CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Color.FromRgb(87, 42, 26)) };
            picture.Height = featured ? 160 : 108;
            picture.Background = new SolidColorBrush(Color.FromRgb(21, 21, 23));
            ImageSource art = LoadDashboardArtwork(tool.Code);
            if (art != null)
                picture.Child = new System.Windows.Shapes.Rectangle { Fill = new ImageBrush(art) { Stretch = Stretch.Uniform }, RadiusX = 8, RadiusY = 8 };
            else picture.Child = DashboardIcon(tool.Icon, featured ? 68 : 42, "ElevBrush");
            stack.Children.Add(picture);
            covers.Add(picture);
            stack.Children.Add(DashboardText(tool.Title, featured ? 20 : 18, "InkBrush", true, new Thickness(0, 7, 0, 2)));
            stack.Children.Add(DashboardText(tool.Description, 14, "MutedBrush", false, new Thickness(0)));
            var button = DashboardButton(stack, delegate { OpenDashboardTool(tool); }, false);
            button.Padding = new Thickness(0);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.VerticalAlignment = VerticalAlignment.Top;
            button.Margin = new Thickness(9, 0, 9, 0);
            System.Windows.Automation.AutomationProperties.SetName(button, tool.Title);
            return button;
        }

        private void DashboardSection(StackPanel page, string heading, string intro, int start, int count, List<Border> covers)
        {
            page.Children.Add(DashboardText(heading, 29, "InkBrush", true, new Thickness(0)));
            page.Children.Add(DashboardText(intro, 14, "MutedBrush", false, new Thickness(0, 3, 0, 14)));
            var grid = new UniformGrid { Columns = count, Margin = new Thickness(-9, 0, -9, 0) };
            for (int i = 0; i < count; i++) grid.Children.Add(DashboardCard(DashboardTools[start + i], start == 0, covers));
            page.Children.Add(grid);
        }

        private StackPanel DashboardPage(string code)
        {
            var body = new StackPanel { Margin = new Thickness(40, 34, 80, 32), MaxWidth = 1450 };
            var scroll = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            RegisterModule(code, scroll);
            return body;
        }

        private static void DashboardHeading(StackPanel page, string title, string intro)
        {
            page.Children.Add(DashboardText(title, 34, "InkBrush", true, new Thickness(0, 0, 0, 6)));
            page.Children.Add(DashboardText(intro, 16, "MutedBrush", false, new Thickness(0, 0, 0, 25)));
        }

        private void DashboardLink(StackPanel page, string title, string description, string icon, Action open)
        {
            var row = new DockPanel();
            var glyph = DashboardIcon(icon, 24, "SignalBrush");
            glyph.Margin = new Thickness(0, 0, 14, 0);
            DockPanel.SetDock(glyph, Dock.Left);
            row.Children.Add(glyph);
            var copy = new StackPanel();
            copy.Children.Add(DashboardText(title, 17, "InkBrush", true, new Thickness(0, 0, 0, 3)));
            if (!string.IsNullOrWhiteSpace(description))
                copy.Children.Add(DashboardText(description, 14, "MutedBrush", false, new Thickness(0)));
            row.Children.Add(copy);
            Button button = DashboardButton(row, open, false);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.Margin = new Thickness(0, 0, 0, 8);
            button.SetResourceReference(Button.BackgroundProperty, "WellBrush");
            System.Windows.Automation.AutomationProperties.SetName(button, title);
            page.Children.Add(button);
        }

        private void BuildDashboardPages()
        {
            var home = new StackPanel { Margin = new Thickness(28, 15, 32, 14), MaxWidth = 1280 };
            var coverTiles = new List<Border>();
            var homeViewport = new ScrollViewer { Content = home, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden };
            RegisterModule("home", homeViewport);
            DashboardSection(home, "Tools", "Create models, collect knowledge, and use your local AI.", 0, 4, coverTiles);
            home.Children.Add(new Border { Height = 20 });
            DashboardSection(home, "Utilities", "Connect apps, compare models, and check your hardware.", 4, 6, coverTiles);
            homeViewport.SizeChanged += delegate
            {
                // Reserve room for the headings, navigation gaps, and wrapped captions.
                double height = Math.Max(104, homeViewport.ActualHeight - 389);
                double featuredWidth = Math.Max(0, (homeViewport.ActualWidth - 116) / 4);
                double utilityWidth = Math.Max(0, (homeViewport.ActualWidth - 152) / 6);
                for (int i = 0; i < coverTiles.Count; i++)
                {
                    double share = i < 4 ? .60 : .40;
                    double width = i < 4 ? featuredWidth : utilityWidth;
                    coverTiles[i].Height = Math.Max(44, Math.Min(width, height * share));
                }
            };

            StackPanel more = DashboardPage("more");
            DashboardHeading(more, "More tools", "Manage training data, inspect model files, and open system controls.");
            foreach (DashboardTool tool in DashboardTools)
                if (tool == DashboardTools[10] || tool == DashboardTools[11])
                    DashboardLink(more, tool.Title, tool.Description, tool.Icon, delegate { OpenDashboardTool(tool); });
            DashboardLink(more, "Toggle light or dark appearance", "Switch the app theme.", "11",
                delegate { WpfTheme.SetThemeMode(Application.Current, this, !WpfTheme.IsPaperMode); });
            DashboardLink(more, "Release GPU memory", "Unload the local model currently held in memory.", "chip", delegate
            {
                System.Threading.Interlocked.Increment(ref NativeWarmGeneration);
                NativeRuntime.Release(); LlamaEngine.StopServer(); RefreshHardwareAsync();
            });
            DashboardLink(more, "Command search", "Find a tool or action. You can also press Ctrl+K.", "06", OpenCommandPalette);

            StackPanel help = DashboardPage("help");
            DashboardHeading(help, "Help", "Choose a task to open the relevant tool.");
            DashboardLink(help, "Build your first model", "Set a name and training method in AI Builder, then pick your examples.", "chip",
                delegate { SwitchModule("01", "AI Builder"); });
            DashboardLink(help, "Find your saved data", "Open the folder containing public datasets, web research, and the knowledge inventory.", "books",
                delegate { Process.Start("explorer.exe", QuoteProcessArgument(ResearchEngine.SortedKnowledgeDir)); });
            DashboardLink(help, "Set up this PC", "Review your GPU and see which local dependencies are installed.", "pc",
                delegate { SwitchModule("09", "Hardware"); });
            DashboardLink(help, "Report a problem", "Open the ACTU issue tracker in your browser.", "chat",
                delegate { Process.Start("https://github.com/the-decrypter/ACTU/issues"); });

            StackPanel models = DashboardPage("models");
            DashboardHeading(models, "Your models", "Open a model in AI Chat or import an ACTU Native checkpoint.");
            Button import = null;
            import = DashboardButton("Import ACTU model", delegate { ImportNativeModel(import); }, true);
            import.HorizontalAlignment = HorizontalAlignment.Left;
            import.Margin = new Thickness(0, 0, 0, 22);
            models.Children.Add(import);
            dashboardModels = new StackPanel();
            models.Children.Add(dashboardModels);
        }

        private void RefreshDashboardModels()
        {
            dashboardModels.Children.Clear();
            var agents = ForgeEngine.ListCreatedAis();
            if (agents.Count == 0)
                dashboardModels.Children.Add(DashboardText("No local models yet. Build one or import an ACTU model.", 16,
                    "MutedBrush", false, new Thickness(0)));
            foreach (ChildAiSpec agent in agents)
            {
                DashboardLink(dashboardModels, agent.Name, agent.Purpose, "models", delegate
                {
                    SwitchModule("03", "AI Chat");
                    ShowWorkspaceView("03", 0);
                    for (int i = 0; i < LoadedAgents.Count; i++)
                        if (LoadedAgents[i].Name == agent.Name) { cAgentCombo.SelectedIndex = i; break; }
                });
            }
        }
    }
}

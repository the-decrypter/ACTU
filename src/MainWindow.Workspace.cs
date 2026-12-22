using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ACTU
{
    public partial class MainWindow
    {
        private readonly Dictionary<string, Action<int>> workspaceViews = new Dictionary<string, Action<int>>();

        private void ShowWorkspaceView(string code, int index)
        {
            Action<int> show;
            if (workspaceViews.TryGetValue(code, out show)) show(index);
        }

        private void RegisterTabbedWorkspace(string code, string[] labels, params FrameworkElement[] views)
        {
            RegisterTabbedWorkspace(code, null, labels, views);
        }

        private void RegisterTabbedWorkspace(string code, FrameworkElement accessory, string[] labels, params FrameworkElement[] views)
        {
            var workspace = new DockPanel();
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
            var tabs = new WrapPanel();
            var deck = new Grid();
            var buttons = new List<Button>();

            Action<int> show = delegate(int index)
            {
                if (index < 0 || index >= views.Length) return;
                for (int i = 0; i < views.Length; i++)
                {
                    views[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
                    if (i == index) buttons[i].SetResourceReference(Button.BackgroundProperty, "SignalSoftBrush");
                    else buttons[i].Background = Brushes.Transparent;
                    System.Windows.Automation.AutomationProperties.SetHelpText(buttons[i], i == index ? "Current view" : "");
                }
            };
            for (int i = 0; i < views.Length; i++)
            {
                int index = i;
                Button button = DashboardButton(labels[i], delegate { show(index); }, false);
                button.Margin = new Thickness(0, 0, 6, 3);
                tabs.Children.Add(button);
                buttons.Add(button);
                deck.Children.Add(views[i]);
            }
            if (accessory != null)
            {
                DockPanel.SetDock(accessory, Dock.Right);
                header.Children.Add(accessory);
            }
            header.Children.Add(tabs);
            DockPanel.SetDock(header, Dock.Top);
            workspace.Children.Add(header);
            workspace.Children.Add(deck);
            workspaceViews.Add(code, show);
            show(0);
            RegisterModule(code, workspace);
        }

        private FrameworkElement FrameWorkspace(string code, FrameworkElement content)
        {
            string title = DashboardPageTitle(code, "");
            string description = "";
            foreach (DashboardTool tool in DashboardTools)
                if (tool.Code == code) { description = tool.Description; break; }
            if (code == "06") description = "Find a model to download, or open a GGUF file already on this PC.";
            if (code == "07") description = "Add reference materials and check what the local knowledge search finds.";
            if (code == "11") description = "Choose update and training defaults for this installation.";

            var page = new DockPanel { Margin = new Thickness(28, 18, 32, 20) };
            var heading = new StackPanel { Margin = new Thickness(0, 0, 0, 22) };
            heading.Children.Add(DashboardText(title, 34, "InkBrush", true, new Thickness(0)));
            if (description.Length > 0)
                heading.Children.Add(DashboardText(description, 15, "MutedBrush", false, new Thickness(0, 5, 0, 0)));
            DockPanel.SetDock(heading, Dock.Top);
            page.Children.Add(heading);

            var body = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12), Child = content };
            body.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            body.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            page.Children.Add(body);
            return page;
        }
    }
}

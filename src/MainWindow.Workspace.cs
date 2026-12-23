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
            var header = new DockPanel { Margin = new Thickness(0,0,0,6) };
            var tabs = new WrapPanel(); header.SetResourceReference(BackgroundProperty,"SurfaceBrush");
            var deck = new Grid();
            var buttons = new List<Button>();

            Action<int> show = delegate(int index)
            {
                if (index < 0 || index >= views.Length) return;
                for (int i = 0; i < views.Length; i++)
                {
                    views[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
                    SelectTab(buttons[i],i==index);
                    System.Windows.Automation.AutomationProperties.SetHelpText(buttons[i], i == index ? "Current view" : "");
                }
            };
            for (int i = 0; i < views.Length; i++)
            {
                int index = i;
                Button button = Tab71(labels[i], delegate { show(index); });
                button.Margin = new Thickness(0,0,1,0);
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
            var page=new DockPanel{Margin=new Thickness(5,4,5,4)};
            if(!workspaceViews.ContainsKey(code)){
                var heading=Label71(DashboardPageTitle(code,""),14,"InkBrush",true);
                heading.Margin=new Thickness(8,3,0,5);
                Dock71(page,heading,Dock.Top);
            }
            page.Children.Add(content);
            return page;
        }
    }
}

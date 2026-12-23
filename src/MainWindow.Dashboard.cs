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
            new DashboardTool("01", "Model trainer", "Fine-tune a model with your examples.", "chip"),
            new DashboardTool("02", "Collect examples", "Collect research and public datasets.", "books"),
            new DashboardTool("03", "Chat", "Chat with local models and files.", "chat"),
            new DashboardTool("13", "Agent team", "Assign roles to models on a shared task.", "crew"),
            new DashboardTool("12", "Local API", "Connect local apps.", "api"),
            new DashboardTool("08", "Evaluation", "Check model replies.", "flask"),
            new DashboardTool("05", "Compare models", "Compare two models.", "compare"),
            new DashboardTool("10", "GPU diagnostics", "NVIDIA diagnostics.", "chip"),
            new DashboardTool("benchmark", "Benchmark", "Measure GPU speed.", "meter"),
            new DashboardTool("09", "Hardware", "PC specs and setup.", "pc"),
            new DashboardTool("04", "Dataset Studio", "Review, edit, or export training pairs.", "table"),
            new DashboardTool("14", "Toolbox", "Inspect GGUF files, estimate token and VRAM needs, and take notes.", "more"),
        };

        private static readonly ControlTemplate DashboardButtonTemplate = (ControlTemplate)XamlReader.Parse(
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
            "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type Button}'>" +
            "<Border x:Name='frame' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' " +
            "BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='1' Padding='{TemplateBinding Padding}'>" +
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
                BorderThickness=new Thickness(0),Content = content, Template = DashboardButtonTemplate, FontSize = 15,
                FontWeight = FontWeights.SemiBold, Padding = new Thickness(13, 8, 13, 8),
                Cursor = System.Windows.Input.Cursors.Hand, VerticalAlignment = VerticalAlignment.Center
            };
            if (accent)
            {
                button.Background = new SolidColorBrush(Color.FromRgb(28, 91, 194));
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

        private bool IsExperimental(DashboardTool entry){
            int i=Array.IndexOf(DashboardTools,entry);
            return i==3||i==4||i==6||i==7||i==8||i==11;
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
            var copy = new StackPanel();
            copy.Children.Add(DashboardText(title, 17, "InkBrush", true, new Thickness(0, 0, 0, 3)));
            if (!string.IsNullOrWhiteSpace(description))
                copy.Children.Add(DashboardText(description, 14, "MutedBrush", false, new Thickness(0)));
            row.Children.Add(copy);
            Button button = DashboardButton(row, open, false);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.Margin = new Thickness(0, 0, 0, 8);
            button.BorderThickness=new Thickness(0,0,0,1);button.SetResourceReference(Button.BorderBrushProperty,"LineBrush");
            System.Windows.Automation.AutomationProperties.SetName(button, title);
            page.Children.Add(button);
        }

        private void BuildDashboardPages()
        {

            StackPanel help = DashboardPage("help");
            DashboardHeading(help,"Local Model Trainer 7.1","Formerly ACTU. Press Ctrl+K to find a command.");
            DashboardLink(help,"Open the data folder","Models, chats and training data on this PC.","",delegate{Process.Start("explorer.exe",LlamaEngine.AppDataDir);});
            DashboardLink(help,"Release model memory","Stop the local inference engine.","",delegate{if(!ForgeEngine.TrainRunning){NativeRuntime.Release();LlamaEngine.StopServer();}});

            DashboardLink(help, "Build your first model", "Set a name and training method in Model trainer, then pick your examples.", "chip",
                delegate { SwitchModule("01", "Model trainer"); });
            DashboardLink(help, "Find your saved data", "Open the folder containing public datasets, web research, and the knowledge inventory.", "books",
                delegate { Process.Start("explorer.exe", QuoteProcessArgument(ResearchEngine.SortedKnowledgeDir)); });
            DashboardLink(help, "Set up this PC", "Review your GPU and see which local dependencies are installed.", "pc",
                delegate { SwitchModule("09", "Hardware"); });
            DashboardLink(help, "Report a problem", "Open the LMT issue tracker in your browser.", "chat",
                delegate { Process.Start("https://github.com/the-decrypter/LMT-Local-Model-Trainer-/issues"); });

            StackPanel models = DashboardPage("models");
            DashboardHeading(models, "Your models", "Open a model in Chat or import an LMT checkpoint.");
            Button import = null;
            import = DashboardButton("Import LMT model", delegate { ImportNativeModel(import); }, true);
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
                dashboardModels.Children.Add(DashboardText("No local models yet. Build one or import an LMT model.", 16,
                    "MutedBrush", false, new Thickness(0)));
            foreach (ChildAiSpec agent in agents)
            {
                DashboardLink(dashboardModels, agent.Name, agent.Purpose, "models", delegate
                {
                    SwitchModule("03", "Chat");
                    ShowWorkspaceView("03", 0);
                    for (int i = 0; i < LoadedAgents.Count; i++)
                        if (LoadedAgents[i].Name == agent.Name) { cAgentCombo.SelectedIndex = i; break; }
                });
            }
        }
    }
}

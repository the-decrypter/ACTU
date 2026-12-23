using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace ACTU
{
    public static class WpfTheme
    {
        public static bool IsPaperMode = false;
        public static FontFamily FontDisplay = new FontFamily("Segoe UI Variable Display, Segoe UI");
        public static FontFamily FontBody    = new FontFamily("Segoe UI");
        public static FontFamily FontMono    = new FontFamily("Cascadia Mono, Consolas");

        private const string StylesXaml = @"<ResourceDictionary
  xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
  xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"">

  <!-- Dynamic Theme Brushes (Swapped live between Graphite and Drafting Paper) -->
  <SolidColorBrush x:Key=""BgBrush"" Color=""#0D0F12""/>
  <SolidColorBrush x:Key=""SurfaceBrush"" Color=""#15181D""/>
  <SolidColorBrush x:Key=""WellBrush"" Color=""#1C2026""/>
  <SolidColorBrush x:Key=""ElevBrush"" Color=""#242933""/>
  <SolidColorBrush x:Key=""LineBrush"" Color=""#30363E""/>
  <SolidColorBrush x:Key=""LineStrongBrush"" Color=""#424B58""/>
  <SolidColorBrush x:Key=""InkBrush"" Color=""#F0F3F8""/>
  <SolidColorBrush x:Key=""MutedBrush"" Color=""#A8B1BF""/>
  <SolidColorBrush x:Key=""DimBrush"" Color=""#97A0AE""/>
  <SolidColorBrush x:Key=""SignalBrush"" Color=""#79B4FF""/>
  <SolidColorBrush x:Key=""SignalSoftBrush"" Color=""#162D4B""/>
  <SolidColorBrush x:Key=""OkBrush"" Color=""#22A06B""/>
  <SolidColorBrush x:Key=""OkSoftBrush"" Color=""#11261D""/>
  <SolidColorBrush x:Key=""WarnBrush"" Color=""#D97706""/>
  <SolidColorBrush x:Key=""WarnSoftBrush"" Color=""#271C0D""/>
  <SolidColorBrush x:Key=""BanBrush"" Color=""#C9372C""/>
  <SolidColorBrush x:Key=""BanSoftBrush"" Color=""#291312""/>
  <SolidColorBrush x:Key=""InfoBrush"" Color=""#3B82F6""/>
  <SolidColorBrush x:Key=""InfoSoftBrush"" Color=""#111E33""/>
  <SolidColorBrush x:Key=""CodeBgBrush"" Color=""#090B0F""/>

  <!-- Thin Sleek Matte ScrollBar -->
  <Style TargetType=""{x:Type ScrollBar}"">

    <Setter Property=""Background"" Value=""{DynamicResource WellBrush}""/>

    <Style.Triggers>

      <Trigger Property=""Orientation"" Value=""Vertical"">

        <Setter Property=""Width"" Value=""6""/>

        <Setter Property=""MinWidth"" Value=""6""/>

        <Setter Property=""Template"">

          <Setter.Value>

            <ControlTemplate TargetType=""{x:Type ScrollBar}"">

              <Grid Background=""{DynamicResource WellBrush}"">

                <Track x:Name=""PART_Track"" IsDirectionReversed=""true"">

                  <Track.Thumb>

                    <Thumb>

                      <Thumb.Template>

                        <ControlTemplate TargetType=""{x:Type Thumb}"">

                          <Border Background=""{DynamicResource LineStrongBrush}"" CornerRadius=""1"" Margin=""1""/>

                        </ControlTemplate>

                      </Thumb.Template>

                    </Thumb>

                  </Track.Thumb>

                </Track>

              </Grid>

            </ControlTemplate>

          </Setter.Value>

        </Setter>

      </Trigger>

      <Trigger Property=""Orientation"" Value=""Horizontal"">

        <Setter Property=""Height"" Value=""9""/>

        <Setter Property=""MinHeight"" Value=""9""/>

        <Setter Property=""Template"">

          <Setter.Value>

            <ControlTemplate TargetType=""{x:Type ScrollBar}"">

              <Grid Background=""{DynamicResource WellBrush}"">

                <Track x:Name=""PART_Track"" IsDirectionReversed=""false"">

                  <Track.Thumb>

                    <Thumb>

                      <Thumb.Template>

                        <ControlTemplate TargetType=""{x:Type Thumb}"">

                          <Border Background=""{DynamicResource LineStrongBrush}"" CornerRadius=""1"" Margin=""1""/>

                        </ControlTemplate>

                      </Thumb.Template>

                    </Thumb>

                  </Track.Thumb>

                </Track>

              </Grid>

            </ControlTemplate>

          </Setter.Value>

        </Setter>

      </Trigger>

    </Style.Triggers>

  </Style>

  <!-- Crisp Flat Button Base -->
  <Style TargetType=""{x:Type Button}"">
    <Setter Property=""Background"" Value=""{DynamicResource ElevBrush}""/>
    <Setter Property=""Foreground"" Value=""{DynamicResource InkBrush}""/>
    <Setter Property=""BorderBrush"" Value=""{DynamicResource LineStrongBrush}""/>
    <Setter Property=""BorderThickness"" Value=""1""/>
    <Setter Property=""Padding"" Value=""11,6""/>
    <Setter Property=""FontSize"" Value=""12""/>
    <Setter Property=""FontWeight"" Value=""SemiBold""/>
    <Setter Property=""Cursor"" Value=""Hand""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""{x:Type Button}"">
          <Border x:Name=""bd"" Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}""
                  BorderThickness=""{TemplateBinding BorderThickness}"" CornerRadius=""2"" Padding=""{TemplateBinding Padding}"">
            <ContentPresenter HorizontalAlignment=""{TemplateBinding HorizontalContentAlignment}"" VerticalAlignment=""Center""/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsMouseOver"" Value=""True"">
              <Setter TargetName=""bd"" Property=""Opacity"" Value=""0.92""/>
              <Setter TargetName=""bd"" Property=""BorderBrush"" Value=""{DynamicResource InkBrush}""/>
            </Trigger>
            <Trigger Property=""IsEnabled"" Value=""False"">
              <Setter TargetName=""bd"" Property=""Opacity"" Value=""0.42""/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Primary Vermilion Button -->
  <Style x:Key=""PrimaryBtn"" TargetType=""{x:Type Button}"" BasedOn=""{StaticResource {x:Type Button}}"">
    <Setter Property=""Background"" Value=""#1C5BC2""/>
    <Setter Property=""Foreground"" Value=""#FFFFFF""/>
    <Setter Property=""BorderBrush"" Value=""#1C5BC2""/>
    <Setter Property=""FontWeight"" Value=""Bold""/>
  </Style>

  <Style x:Key=""OkBtn"" TargetType=""{x:Type Button}"" BasedOn=""{StaticResource {x:Type Button}}"">
    <Setter Property=""Background"" Value=""{DynamicResource OkSoftBrush}""/>
    <Setter Property=""Foreground"" Value=""{DynamicResource OkBrush}""/>
    <Setter Property=""BorderBrush"" Value=""{DynamicResource OkBrush}""/>
  </Style>

  <Style x:Key=""WarnBtn"" TargetType=""{x:Type Button}"" BasedOn=""{StaticResource {x:Type Button}}"">
    <Setter Property=""Background"" Value=""{DynamicResource WarnSoftBrush}""/>
    <Setter Property=""Foreground"" Value=""{DynamicResource WarnBrush}""/>
    <Setter Property=""BorderBrush"" Value=""{DynamicResource WarnBrush}""/>
  </Style>

  <Style x:Key=""BanBtn"" TargetType=""{x:Type Button}"" BasedOn=""{StaticResource {x:Type Button}}"">
    <Setter Property=""Background"" Value=""{DynamicResource BanSoftBrush}""/>
    <Setter Property=""Foreground"" Value=""{DynamicResource BanBrush}""/>
    <Setter Property=""BorderBrush"" Value=""{DynamicResource BanBrush}""/>
  </Style>

  <!-- Crisp Flat TextBox -->
  <Style TargetType=""{x:Type TextBox}"">
    <Setter Property=""Background"" Value=""{DynamicResource WellBrush}""/>
    <Setter Property=""Foreground"" Value=""{DynamicResource InkBrush}""/>
    <Setter Property=""CaretBrush"" Value=""{DynamicResource SignalBrush}""/>
    <Setter Property=""BorderBrush"" Value=""{DynamicResource LineStrongBrush}""/>
    <Setter Property=""BorderThickness"" Value=""1""/>
    <Setter Property=""Padding"" Value=""8,6""/>
    <Setter Property=""FontSize"" Value=""13""/>
    <Setter Property=""SelectionBrush"" Value=""{DynamicResource SignalBrush}""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""{x:Type TextBox}"">
          <Border Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}""
                  BorderThickness=""{TemplateBinding BorderThickness}"" CornerRadius=""2"">
            <ScrollViewer x:Name=""PART_ContentHost"" Margin=""{TemplateBinding Padding}""
                          Focusable=""False"" HorizontalScrollBarVisibility=""{TemplateBinding HorizontalScrollBarVisibility}""
                          VerticalScrollBarVisibility=""{TemplateBinding VerticalScrollBarVisibility}""/>
          </Border>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
    <Style.Triggers>
      <Trigger Property=""IsKeyboardFocused"" Value=""True"">
        <Setter Property=""BorderBrush"" Value=""{DynamicResource SignalBrush}""/>
      </Trigger>
    </Style.Triggers>
  </Style>

  <!-- Matte Industrial ComboBox (Zero Grey Win32 Chrome!) -->
  <Style TargetType=""{x:Type ComboBoxItem}"">
    <Setter Property=""Background"" Value=""{DynamicResource WellBrush}""/>
    <Setter Property=""Foreground"" Value=""{DynamicResource InkBrush}""/>
    <Setter Property=""Padding"" Value=""8,6""/>
    <Setter Property=""FontSize"" Value=""12.5""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""{x:Type ComboBoxItem}"">
          <Border x:Name=""itemBd"" Background=""{TemplateBinding Background}"" Padding=""{TemplateBinding Padding}"">
            <ContentPresenter/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsHighlighted"" Value=""True"">
              <Setter TargetName=""itemBd"" Property=""Background"" Value=""{DynamicResource SignalSoftBrush}""/>
              <Setter Property=""Foreground"" Value=""{DynamicResource InkBrush}""/>
            </Trigger>
            <Trigger Property=""IsSelected"" Value=""True"">
              <Setter TargetName=""itemBd"" Property=""Background"" Value=""{DynamicResource ElevBrush}""/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType=""{x:Type ComboBox}"">
    <Setter Property=""Background"" Value=""{DynamicResource WellBrush}""/>
    <Setter Property=""Foreground"" Value=""{DynamicResource InkBrush}""/>
    <Setter Property=""BorderBrush"" Value=""{DynamicResource LineStrongBrush}""/>
    <Setter Property=""BorderThickness"" Value=""1""/>
    <Setter Property=""Padding"" Value=""8,6""/>
    <Setter Property=""FontSize"" Value=""12.5""/>
    <Setter Property=""Cursor"" Value=""Hand""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""{x:Type ComboBox}"">
          <Grid>
            <ToggleButton x:Name=""ToggleButton"" Focusable=""False"" ClickMode=""Press""
                          IsChecked=""{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}"">
              <ToggleButton.Template>
                <ControlTemplate TargetType=""{x:Type ToggleButton}"">
                  <Border Background=""{DynamicResource WellBrush}"" BorderBrush=""{DynamicResource LineStrongBrush}"" BorderThickness=""1"" CornerRadius=""2"">
                    <Grid>
                      <Grid.ColumnDefinitions>
                        <ColumnDefinition Width=""*""/>
                        <ColumnDefinition Width=""24""/>
                      </Grid.ColumnDefinitions>
                      <TextBlock Grid.Column=""1"" Text=""⌄"" Foreground=""{DynamicResource MutedBrush}"" FontFamily=""Consolas"" FontSize=""11"" HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
                    </Grid>
                  </Border>
                </ControlTemplate>
              </ToggleButton.Template>
            </ToggleButton>
            <ContentPresenter Margin=""9,6,26,6"" IsHitTestVisible=""False"" Content=""{TemplateBinding SelectionBoxItem}""
                              ContentTemplate=""{TemplateBinding SelectionBoxItemTemplate}"" VerticalAlignment=""Center"" HorizontalAlignment=""Left""/>
            <Popup x:Name=""Popup"" Placement=""Bottom"" IsOpen=""{TemplateBinding IsDropDownOpen}"" AllowsTransparency=""True"" Focusable=""False"" PopupAnimation=""None"">
              <Border MinWidth=""{TemplateBinding ActualWidth}"" MaxHeight=""280"" Background=""{DynamicResource WellBrush}""
                      BorderBrush=""{DynamicResource LineStrongBrush}"" BorderThickness=""1"">
                <ScrollViewer VerticalScrollBarVisibility=""Auto"">
                  <StackPanel IsItemsHost=""True""/>
                </ScrollViewer>
              </Border>
            </Popup>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Crisp Flat CheckBox -->
  <Style TargetType=""{x:Type CheckBox}"">
    <Setter Property=""Foreground"" Value=""{DynamicResource InkBrush}""/>
    <Setter Property=""FontSize"" Value=""12.5""/>
    <Setter Property=""Cursor"" Value=""Hand""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""{x:Type CheckBox}"">
          <StackPanel Orientation=""Horizontal"" VerticalAlignment=""Center"">
            <Border x:Name=""box"" Width=""15"" Height=""15"" Background=""{DynamicResource WellBrush}""
                    BorderBrush=""{DynamicResource LineStrongBrush}"" BorderThickness=""1"" CornerRadius=""2"" Margin=""0,0,7,0"">
              <Path x:Name=""mark"" Data=""M 1,5 L 4,8 L 9,2"" Stroke=""White"" StrokeThickness=""1.5""
                    StrokeStartLineCap=""Round"" StrokeEndLineCap=""Round"" HorizontalAlignment=""Center""
                    VerticalAlignment=""Center"" Visibility=""Collapsed""/>
            </Border>
            <ContentPresenter VerticalAlignment=""Center""/>
          </StackPanel>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsChecked"" Value=""True"">
              <Setter TargetName=""box"" Property=""Background"" Value=""{DynamicResource SignalBrush}""/>
              <Setter TargetName=""box"" Property=""BorderBrush"" Value=""{DynamicResource SignalBrush}""/>
              <Setter TargetName=""mark"" Property=""Visibility"" Value=""Visible""/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Crisp Flat RadioButton -->
  <Style TargetType=""{x:Type RadioButton}"">
    <Setter Property=""Foreground"" Value=""{DynamicResource InkBrush}""/>
    <Setter Property=""FontSize"" Value=""12.5""/>
    <Setter Property=""Cursor"" Value=""Hand""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""{x:Type RadioButton}"">
          <StackPanel Orientation=""Horizontal"" VerticalAlignment=""Center"">
            <Border x:Name=""dotBd"" Width=""15"" Height=""15"" Background=""{DynamicResource WellBrush}""
                    BorderBrush=""{DynamicResource LineStrongBrush}"" BorderThickness=""1"" CornerRadius=""2"" Margin=""0,0,7,0"">
              <Ellipse x:Name=""dot"" Width=""7"" Height=""7"" Fill=""{DynamicResource SignalBrush}"" Visibility=""Collapsed""/>
            </Border>
            <ContentPresenter VerticalAlignment=""Center""/>
          </StackPanel>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsChecked"" Value=""True"">
              <Setter TargetName=""dotBd"" Property=""BorderBrush"" Value=""{DynamicResource SignalBrush}""/>
              <Setter TargetName=""dot"" Property=""Visibility"" Value=""Visible""/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Sleek Hardware Vermilion Slider -->
  <Style TargetType=""{x:Type Slider}"">
    <Setter Property=""Height"" Value=""22""/>
    <Setter Property=""IsMoveToPointEnabled"" Value=""True""/>
    <Setter Property=""Cursor"" Value=""Hand""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""{x:Type Slider}"">
          <Grid VerticalAlignment=""Center"">
            <Border Height=""5"" Background=""{DynamicResource WellBrush}"" BorderBrush=""{DynamicResource LineStrongBrush}"" BorderThickness=""1"" CornerRadius=""1""/>
            <Track x:Name=""PART_Track"">
              <Track.DecreaseRepeatButton>
                <RepeatButton Command=""{x:Static Slider.DecreaseLarge}"">
                  <RepeatButton.Template>
                    <ControlTemplate TargetType=""{x:Type RepeatButton}"">
                      <Border Height=""5"" Background=""{DynamicResource SignalBrush}"" CornerRadius=""1""/>
                    </ControlTemplate>
                  </RepeatButton.Template>
                </RepeatButton>
              </Track.DecreaseRepeatButton>
              <Track.IncreaseRepeatButton>
                <RepeatButton Command=""{x:Static Slider.IncreaseLarge}"">
                  <RepeatButton.Template>
                    <ControlTemplate TargetType=""{x:Type RepeatButton}"">
                      <Border Height=""5"" Background=""Transparent""/>
                    </ControlTemplate>
                  </RepeatButton.Template>
                </RepeatButton>
              </Track.IncreaseRepeatButton>
              <Track.Thumb>
                <Thumb Width=""9"" Height=""16"">
                  <Thumb.Template>
                    <ControlTemplate TargetType=""{x:Type Thumb}"">
                      <Border Background=""{DynamicResource InkBrush}"" BorderBrush=""{DynamicResource BgBrush}"" BorderThickness=""1"" CornerRadius=""1""/>
                    </ControlTemplate>
                  </Thumb.Template>
                </Thumb>
              </Track.Thumb>
            </Track>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Industrial Hairline DataGrid -->
  <Style TargetType=""{x:Type DataGrid}"">
    <Setter Property=""Background"" Value=""{DynamicResource WellBrush}""/>
    <Setter Property=""Foreground"" Value=""{DynamicResource InkBrush}""/>
    <Setter Property=""BorderBrush"" Value=""{DynamicResource LineBrush}""/>
    <Setter Property=""BorderThickness"" Value=""1""/>
    <Setter Property=""RowHeight"" Value=""32""/>
    <Setter Property=""RowBackground"" Value=""{DynamicResource WellBrush}""/>
    <Setter Property=""AlternatingRowBackground"" Value=""{DynamicResource SurfaceBrush}""/>
    <Setter Property=""HorizontalGridLinesBrush"" Value=""{DynamicResource LineBrush}""/>
    <Setter Property=""VerticalGridLinesBrush"" Value=""Transparent""/>
    <Setter Property=""HeadersVisibility"" Value=""Column""/>
    <Setter Property=""AutoGenerateColumns"" Value=""False""/>
    <Setter Property=""CanUserAddRows"" Value=""False""/>
    <Setter Property=""SelectionMode"" Value=""Single""/>
    <Setter Property=""FontFamily"" Value=""Segoe UI""/>
    <Setter Property=""FontSize"" Value=""13""/>
  </Style>

  <Style TargetType=""{x:Type DataGridColumnHeader}"">
    <Setter Property=""Background"" Value=""{DynamicResource SurfaceBrush}""/>
    <Setter Property=""Foreground"" Value=""{DynamicResource MutedBrush}""/>
    <Setter Property=""BorderBrush"" Value=""{DynamicResource LineStrongBrush}""/>
    <Setter Property=""BorderThickness"" Value=""0,0,0,1""/>
    <Setter Property=""Padding"" Value=""8,6""/>
    <Setter Property=""FontFamily"" Value=""Segoe UI""/>
    <Setter Property=""FontSize"" Value=""13""/>
    <Setter Property=""FontWeight"" Value=""SemiBold""/>
  </Style>

  <Style TargetType=""{x:Type DataGridCell}"">
    <Setter Property=""Padding"" Value=""8,6""/>
    <Setter Property=""BorderThickness"" Value=""0""/>
    <Setter Property=""Foreground"" Value=""{DynamicResource InkBrush}""/>
    <Style.Triggers>
      <Trigger Property=""IsSelected"" Value=""True"">
        <Setter Property=""Background"" Value=""{DynamicResource SignalSoftBrush}""/>
        <Setter Property=""Foreground"" Value=""{DynamicResource InkBrush}""/>
      </Trigger>
    </Style.Triggers>
  </Style>

  <!-- Matte ListBoxItem (No ugly Windows blue highlight) -->
  <Style TargetType=""{x:Type ListBoxItem}"">
    <Setter Property=""Background"" Value=""Transparent""/>
    <Setter Property=""Foreground"" Value=""{DynamicResource MutedBrush}""/>
    <Setter Property=""Padding"" Value=""10,7""/>
    <Setter Property=""Cursor"" Value=""Hand""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""{x:Type ListBoxItem}"">
          <Border x:Name=""lbd"" Background=""{TemplateBinding Background}"" BorderBrush=""{DynamicResource LineBrush}"" BorderThickness=""2,0,0,1"" Padding=""{TemplateBinding Padding}"">
            <ContentPresenter/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsMouseOver"" Value=""True"">
              <Setter TargetName=""lbd"" Property=""Background"" Value=""{DynamicResource ElevBrush}""/>
              <Setter Property=""Foreground"" Value=""{DynamicResource InkBrush}""/>
            </Trigger>
            <Trigger Property=""IsSelected"" Value=""True"">
              <Setter TargetName=""lbd"" Property=""Background"" Value=""{DynamicResource SignalSoftBrush}""/>
              <Setter TargetName=""lbd"" Property=""BorderBrush"" Value=""{DynamicResource SignalBrush}""/>
              <Setter Property=""Foreground"" Value=""{DynamicResource InkBrush}""/>
              <Setter Property=""FontWeight"" Value=""SemiBold""/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Crisp Matte Expander (Visible Arrow in Dark & Paper Mode) -->
  <Style TargetType=""{x:Type Expander}"">
    <Setter Property=""Foreground"" Value=""{DynamicResource InkBrush}""/>
    <Setter Property=""Background"" Value=""{DynamicResource SurfaceBrush}""/>
    <Setter Property=""BorderBrush"" Value=""{DynamicResource LineBrush}""/>
    <Setter Property=""BorderThickness"" Value=""1""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""{x:Type Expander}"">
          <Border Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}"" BorderThickness=""{TemplateBinding BorderThickness}"" CornerRadius=""2"">
            <DockPanel>
              <ToggleButton x:Name=""HeaderSite"" DockPanel.Dock=""Top"" IsChecked=""{Binding IsExpanded, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}"" Cursor=""Hand"">
                <ToggleButton.Template>
                  <ControlTemplate TargetType=""{x:Type ToggleButton}"">
                    <Border Background=""{DynamicResource ElevBrush}"" Padding=""10,7"">
                      <DockPanel>
                        <TextBlock x:Name=""arrow"" DockPanel.Dock=""Right"" Text=""[+]"" FontFamily=""Consolas"" FontSize=""11"" Foreground=""{DynamicResource SignalBrush}"" VerticalAlignment=""Center""/>
                        <ContentPresenter ContentSource=""Content"" TextElement.Foreground=""{DynamicResource InkBrush}"" VerticalAlignment=""Center""/>
                      </DockPanel>
                    </Border>
                    <ControlTemplate.Triggers>
                      <Trigger Property=""IsChecked"" Value=""True"">
                        <Setter TargetName=""arrow"" Property=""Text"" Value=""[-]""/>
                      </Trigger>
                    </ControlTemplate.Triggers>
                  </ControlTemplate>
                </ToggleButton.Template>
                <ContentPresenter ContentSource=""Header"" TextElement.Foreground=""{DynamicResource InkBrush}""/>
              </ToggleButton>
              <ContentPresenter x:Name=""ExpandSite"" Visibility=""Collapsed"" Margin=""10,6,10,10""/>
            </DockPanel>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsExpanded"" Value=""True"">
              <Setter TargetName=""ExpandSite"" Property=""Visibility"" Value=""Visible""/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
</ResourceDictionary>";

        public static void LoadInto(Application app)
        {
            ResourceDictionary dict = (ResourceDictionary)XamlReader.Parse(StylesXaml);
            app.Resources.MergedDictionaries.Add(dict);
        }

        private static SolidColorBrush B(string hex)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        }

        public static void SetThemeMode(Application app, Window win, bool paper)
        {
            IsPaperMode = paper;
            ResourceDictionary r = app.Resources;
            if (!paper)
            {
                r["BgBrush"]         = B("#0D0F12");
                r["SurfaceBrush"]    = B("#15181D");
                r["WellBrush"]       = B("#1C2026");
                r["ElevBrush"]       = B("#242933");
                r["LineBrush"]       = B("#30363E");
                r["LineStrongBrush"] = B("#424B58");
                r["InkBrush"]        = B("#F0F3F8");
                r["MutedBrush"]      = B("#A8B1BF");
                r["DimBrush"]        = B("#97A0AE");
                r["SignalBrush"]     = B("#79B4FF");
                r["SignalSoftBrush"] = B("#162D4B");
                r["OkBrush"]         = B("#22A06B");
                r["OkSoftBrush"]     = B("#11261D");
                r["WarnBrush"]       = B("#D97706");
                r["WarnSoftBrush"]   = B("#271C0D");
                r["BanBrush"]        = B("#C9372C");
                r["BanSoftBrush"]    = B("#291312");
                r["InfoBrush"]       = B("#3B82F6");
                r["InfoSoftBrush"]   = B("#111E33");
                r["CodeBgBrush"]     = B("#090B0F");
            }
            else
            {
                r["BgBrush"]         = B("#FFFFFF");
                r["SurfaceBrush"]    = B("#FFFFFF");
                r["WellBrush"]       = B("#F1F4F9");
                r["ElevBrush"]       = B("#FFFFFF");
                r["LineBrush"]       = B("#E8E1DA");
                r["LineStrongBrush"] = B("#C9BDB3");
                r["InkBrush"]        = B("#211B17");
                r["MutedBrush"]      = B("#5A5048");
                r["DimBrush"]        = B("#695E55");
                r["SignalBrush"]     = B("#174FAD");
                r["SignalSoftBrush"] = B("#E4EEFF");
                r["OkBrush"]         = B("#1B7F55");
                r["OkSoftBrush"]     = B("#E5F5EE");
                r["WarnBrush"]       = B("#B45309");
                r["WarnSoftBrush"]   = B("#FEF3C7");
                r["BanBrush"]        = B("#B42318");
                r["BanSoftBrush"]    = B("#FDECEB");
                r["InfoBrush"]       = B("#1D4ED8");
                r["InfoSoftBrush"]   = B("#DBEAFE");
                r["CodeBgBrush"]     = B("#F1F4F9");
            }
            if (win != null) Theme.ApplyDarkTitleBar(win, !paper);
        }

        public static Border SectionHeader(string title, UIElement rightSlot)
        {
            Border bd = new Border();
            bd.BorderThickness = new Thickness(0, 0, 0, 1);
            bd.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            bd.Padding = new Thickness(0, 0, 0, 7);
            bd.Margin = new Thickness(0, 0, 0, 10);

            DockPanel dp = new DockPanel();
            if (rightSlot != null)
            {
                DockPanel.SetDock(rightSlot, Dock.Right);
                dp.Children.Add(rightSlot);
            }
            TextBlock tb = new TextBlock();
            tb.Text = title;
            tb.FontFamily = FontDisplay;
            tb.FontSize = 18;
            tb.FontWeight = FontWeights.Bold;
            tb.SetResourceReference(TextBlock.ForegroundProperty, "InkBrush");
            tb.VerticalAlignment = VerticalAlignment.Center;
            dp.Children.Add(tb);
            bd.Child = dp;
            return bd;
        }

        public static StackPanel Field(string label, UIElement input)
        {
            StackPanel sp = new StackPanel();
            sp.Margin = new Thickness(0, 0, 0, 8);
            TextBlock l = new TextBlock();
            l.Text = label;
            l.FontSize = 13;
            l.FontWeight = FontWeights.SemiBold;
            l.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            l.Margin = new Thickness(0, 2, 0, 4);
            sp.Children.Add(l);
            sp.Children.Add(input);
            return sp;
        }

        public static Button Btn(string text, string styleKey)
        {
            Button b = new Button();
            b.Content = text;
            if (!string.IsNullOrEmpty(styleKey)) b.SetResourceReference(FrameworkElement.StyleProperty, styleKey);
            return b;
        }

        public static TextBox ConsoleBox(double minHeight)
        {
            TextBox tb = new TextBox();
            tb.IsReadOnly = true;
            tb.AcceptsReturn = true;
            tb.TextWrapping = TextWrapping.Wrap;
            tb.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            tb.FontFamily = FontMono;
            tb.FontSize = 11.5;
            tb.MinHeight = minHeight;
            tb.SetResourceReference(TextBox.BackgroundProperty, "CodeBgBrush");
            tb.SetResourceReference(TextBox.ForegroundProperty, "InkBrush");
            tb.SetResourceReference(TextBox.BorderBrushProperty, "LineBrush");
            tb.Padding = new Thickness(10, 8, 10, 8);
            return tb;
        }

        public static Border MeterBar(out Border fillRef, double height)
        {
            Border outer = new Border();
            outer.Height = height;
            outer.SetResourceReference(Border.BackgroundProperty, "WellBrush");
            outer.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            outer.BorderThickness = new Thickness(1);
            outer.SnapsToDevicePixels = true;

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100, GridUnitType.Star) });

            Border fill = new Border();
            fill.SetResourceReference(Border.BackgroundProperty, "SignalBrush");
            Grid.SetColumn(fill, 0);
            g.Children.Add(fill);
            outer.Child = g;
            fillRef = fill;
            return outer;
        }

        public static void SetMeterPercent(Border outer, Border fill, double pct)
        {
            double clamped = Math.Max(0.0, Math.Min(100.0, pct));
            Grid g = outer.Child as Grid;
            if (g != null && g.ColumnDefinitions.Count >= 2)
            {
                g.ColumnDefinitions[0].Width = new GridLength(clamped, GridUnitType.Star);
                g.ColumnDefinitions[1].Width = new GridLength(Math.Max(0.001, 100.0 - clamped), GridUnitType.Star);
            }
        }

        public static Grid TwoCol(UIElement left, UIElement right, double gap)
        {
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(gap) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(left, 0);
            Grid.SetColumn(right, 2);
            g.Children.Add(left);
            g.Children.Add(right);
            return g;
        }

        public static Grid ThreeCol(UIElement c0, UIElement c1, UIElement c2, double gap)
        {
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(gap) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(gap) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(c0, 0); Grid.SetColumn(c1, 2); Grid.SetColumn(c2, 4);
            g.Children.Add(c0); g.Children.Add(c1); g.Children.Add(c2);
            return g;
        }

        public static Grid SliderRow(string label, double min, double max, double val, double tick, string suffix, out Slider sliderRef, out TextBlock valLblRef, Action onChanged)
        {
            Grid g = new Grid();
            g.Margin = new Thickness(0, 0, 0, 6);
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock lbl = new TextBlock { Text = label, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 2) };
            lbl.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            TextBlock vLbl = new TextBlock { Text = (tick < 1.0 ? val.ToString("F2") : ((int)Math.Round(val)).ToString()) + suffix, FontFamily = FontMono, FontSize = 11.5, FontWeight = FontWeights.Bold, Margin = new Thickness(8, 2, 0, 2) };
            vLbl.SetResourceReference(TextBlock.ForegroundProperty, "InkBrush");

            Slider sl = new Slider { Minimum = min, Maximum = max, Value = val, TickFrequency = tick, IsSnapToTickEnabled = true };
            sl.ValueChanged += new RoutedPropertyChangedEventHandler<double>(delegate(object s, RoutedPropertyChangedEventArgs<double> e)
            {
                vLbl.Text = (tick < 1.0 ? sl.Value.ToString("F2") : ((int)Math.Round(sl.Value)).ToString()) + suffix;
                if (onChanged != null) onChanged();
            });

            Grid.SetRow(lbl, 0); Grid.SetColumn(lbl, 0);
            Grid.SetRow(vLbl, 0); Grid.SetColumn(vLbl, 1);
            Grid.SetRow(sl, 1); Grid.SetColumn(sl, 0); Grid.SetColumnSpan(sl, 2);
            g.Children.Add(lbl); g.Children.Add(vLbl); g.Children.Add(sl);
            sliderRef = sl; valLblRef = vLbl;
            return g;
        }
    }

    // Crisp Good At / Bad At Trait Toggle Pill (Native WPF)
    public class TraitChip : Button
    {
        public bool IsGood;
        public bool IsOn;

        public TraitChip(string text, bool isGood, bool initial)
        {
            this.Content = text;
            this.IsGood = isGood;
            this.IsOn = initial;
            this.Padding = new Thickness(8, 4, 8, 4);
            this.Margin = new Thickness(0, 0, 5, 5);
            this.FontSize = 11;
            this.FontWeight = FontWeights.SemiBold;
            ApplyLook();
            this.Click += new RoutedEventHandler(delegate(object s, RoutedEventArgs e)
            {
                IsOn = !IsOn;
                ApplyLook();
            });
        }

        public void SetOn(bool on) { IsOn = on; ApplyLook(); }

        private void ApplyLook()
        {
            if (IsOn)
            {
                if (IsGood)
                {
                    this.SetResourceReference(BackgroundProperty, "OkSoftBrush");
                    this.SetResourceReference(ForegroundProperty, "OkBrush");
                    this.SetResourceReference(BorderBrushProperty, "OkBrush");
                }
                else
                {
                    this.SetResourceReference(BackgroundProperty, "BanSoftBrush");
                    this.SetResourceReference(ForegroundProperty, "BanBrush");
                    this.SetResourceReference(BorderBrushProperty, "BanBrush");
                }
            }
            else
            {
                this.SetResourceReference(BackgroundProperty, "WellBrush");
                this.SetResourceReference(ForegroundProperty, "MutedBrush");
                this.SetResourceReference(BorderBrushProperty, "LineStrongBrush");
            }
        }
    }
}

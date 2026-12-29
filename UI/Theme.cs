using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

using Veletapp.Core;

namespace Veletapp.UI;

/// <summary>Text that shows itself in the person's language, whoever writes it and whenever.</summary>
internal sealed class Words : TextBlock
{
    static Words() => TextProperty.OverrideMetadata(typeof(Words), new FrameworkPropertyMetadata("", null, (_, v) => L.T(v as string ?? "")));
    /// <summary>After changing language.</summary>
    public void Again() => CoerceValue(TextProperty);
}

/// <summary>Colours, control looks and small builders shared by every page.</summary>
internal static class Theme
{
    // The blue hour in Sierra Nevada: night blues, snow for what matters, and pine and embers only for states.
    public static readonly Brush Night = B("#141B2D"), Side = B("#101626"), Panel = B("#1C253B"), Raised = B("#2A3654"), Line = B("#2A3654"),
        Ink = B("#EEF2F8"), Dim = B("#9AA7C2"), Faint = B("#64728F"), Green = B("#4CC38A"), GreenDark = B("#1D3B38"), Red = B("#FF6B57"), Clear = Brushes.Transparent;
    /// <summary>The letters of road and mountain signs, for names and figures.</summary>
    public static readonly FontFamily Display = new("Bahnschrift, Segoe UI Variable Display, Segoe UI");
    public static Brush Fade(string argb) => B(argb);
    public static Brush Down(params object[] stops) { var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) }; for (int i = 0; i + 1 < stops.Length; i += 2) b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString((string)stops[i]), Convert.ToDouble(stops[i + 1]))); b.Freeze(); return b; }

    public static Brush B(string hex) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }
    public static Brush B(int rgb) { var b = new SolidColorBrush(C(rgb)); b.Freeze(); return b; }
    public static Color C(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    private static readonly FontFamily Body = new("Segoe UI Variable Text, Segoe UI");
    public static readonly FontFamily Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public static void Apply(Application app) => app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(Styles));

    // ---- builders --------------------------------------------------------------------------

    public static TextBlock Text(string s, double size = 13.5, Brush? color = null, FontWeight? weight = null, bool wrap = true) => new Words
    { Text = s, FontFamily = size >= 17 ? Display : Body, FontSize = size, Foreground = color ?? Ink, FontWeight = weight ?? FontWeights.Normal, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };

    public static TextBlock Icon(string glyph, double size = 16, Brush? color = null) => new()
    { Text = glyph, FontFamily = Icons, FontSize = size, Foreground = color ?? Ink, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };

    /// <summary>A section: what it is about on the left, its settings on the right with a line between them.</summary>
    public static Border Card(UIElement content, string? title = null, string? note = null)
    {
        Ruled(content);
        if (title is null) return new Border { Margin = new Thickness(0, 0, 0, 26), Child = content };
        return Section(content, title, note);
    }

    private static void Ruled(UIElement content)
    {
        if (content is not StackPanel { Orientation: Orientation.Vertical } rows) return;
        foreach (UIElement x in rows.Children) Ruled(x);
        for (int i = 1; i < rows.Children.Count; i++)
                if (rows.Children[i] is Grid { Tag: "row" } g && rows.Children[i - 1] is Grid { Tag: "row" })
                { var line = new Border { Height = 1, Background = Line, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -8, 0, 0), SnapsToDevicePixels = true }; Grid.SetColumnSpan(line, 2); g.Children.Add(line); }
    }

    private static Border Section(UIElement content, string title, string? note)
    {
        var s = new Grid(); s.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(212) }); s.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) }); s.ColumnDefinitions.Add(new ColumnDefinition());
        var about = Column(With(Text(title, 18, weight: FontWeights.SemiBold), t => t.Margin = new Thickness(0, 9, 0, 0))); about.VerticalAlignment = VerticalAlignment.Top;
        if (note is not null) about.Children.Add(With(Text(note, 13, Dim), t => { t.Margin = new Thickness(0, 5, 0, 8); t.LineHeight = 18; }));
        Grid.SetColumn(content, 2); s.Children.Add(about); s.Children.Add(content);
        return new Border { Margin = new Thickness(0, 0, 0, 40), Child = s };
    }

    /// <summary>Something to press that keeps the look of what is inside.</summary>
    public static Button Bare(UIElement content, string name, Action click)
    {
        var b = new Button { Content = content, Style = (Style)Application.Current.FindResource("Bare") }; System.Windows.Automation.AutomationProperties.SetName(b, L.T(name)); b.Click += (_, _) => click(); return b;
    }

    /// <summary>White glyph on a coloured rounded square, as in iOS' Settings.</summary>
    public static Border Badge(string glyph, string color, double size = 28) => new()
    { Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.25), Background = B(color), Child = Icon(glyph, size * 0.54, Brushes.White), VerticalAlignment = VerticalAlignment.Center };

    public static StackPanel Column(params UIElement[] items) { var s = new StackPanel(); foreach (var i in items) s.Children.Add(i); return s; }
    public static StackPanel Row(params UIElement[] items) { var s = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var i in items) s.Children.Add(i); return s; }

    /// <summary>A label (and an optional explanation) on the left, its control on the right.</summary>
    public static Grid Setting(string label, FrameworkElement control, string? note = null)
    {
        var g = new Grid { Margin = new Thickness(0, 8, 0, 8), MinHeight = 32, Tag = "row" };
        g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var t = Column(Text(label, 14.5)); if (note is not null) t.Children.Add(With(Text(note, 12.5, Dim), n => n.Margin = new Thickness(0, 2, 0, 0)));
        t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 20, 0);
        control.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(control, 1);
        System.Windows.Automation.AutomationProperties.SetName(control, L.T(label));
        g.Children.Add(t); g.Children.Add(control);
        return g;
    }

    public static Button Button(string text, Action click, bool primary = false, string? icon = null)
    {
        var fg = primary ? Night : Ink;
        object c = icon is null ? Text(text, 14, fg, FontWeights.SemiBold, false) : Row(With(Icon(icon, 14, fg), i => i.Margin = new Thickness(0, 0, 8, 0)), Text(text, 14, fg, FontWeights.SemiBold, false));
        var b = new Button { Content = c, Background = primary ? Ink : Raised, HorizontalAlignment = HorizontalAlignment.Left };
        System.Windows.Automation.AutomationProperties.SetName(b, L.T(text));
        b.Click += (_, _) => click();
        return b;
    }

    public static CheckBox Switch(bool on, Action<bool> set)
    {
        var c = new CheckBox { IsChecked = on };
        c.Click += (_, _) => set(c.IsChecked == true);
        return c;
    }

    public static StackPanel Slider(double min, double max, double value, double step, Func<double, string> show, Action<double> set, double width = 220, bool onRelease = false)
    {
        var label = With(Text(show(value), 13, Dim, wrap: false), t => { t.Width = 74; t.TextAlignment = TextAlignment.Right; });
        var s = new Slider { Minimum = min, Maximum = max, Value = value, TickFrequency = step, IsSnapToTickEnabled = true, SmallChange = step, LargeChange = step * 5, Width = width, IsMoveToPointEnabled = true };
        bool dragging = false;
        s.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => dragging = true));
        s.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => { dragging = false; if (onRelease) set(s.Value); }));
        s.ValueChanged += (_, e) => { label.Text = show(e.NewValue); if (!onRelease || !dragging) set(e.NewValue); };
        return Row(s, label);
    }

    /// <summary>A menu, or side-by-side segments when there are only two or three short choices.</summary>
    public static FrameworkElement Combo<T>((T Value, string Name)[] items, T value, Action<T> set, double width = 220)
    {
        int letters = 0; items = Array.ConvertAll(items, i => (i.Value, L.T(i.Name))); foreach (var i in items) letters += i.Name.Length;
        if (items.Length is 2 or 3 && letters <= 34) return Segments(items, value, set);
        var c = new ComboBox { Width = width };
        foreach (var i in items) { c.Items.Add(i.Name); if (Equals(i.Value, value)) c.SelectedIndex = c.Items.Count - 1; }
        c.SelectionChanged += (_, _) => { if (c.SelectedIndex >= 0) set(items[c.SelectedIndex].Value); };
        return c;
    }

    private static Border Segments<T>((T Value, string Name)[] items, T value, Action<T> set)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var i in items)
        {
            var b = new RadioButton { Content = i.Name, IsChecked = Equals(i.Value, value), Style = (Style)Application.Current.FindResource("Segment") };
            b.Checked += (_, _) => set(i.Value); row.Children.Add(b);
        }
        return new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(3), Child = row };
    }

    public static TextBox Box(string value, Action<string> set, double width = 260)
    {
        var t = new TextBox { Text = value, Width = width };
        t.TextChanged += (_, _) => set(t.Text);
        return t;
    }

    public static void Name(DependencyObject o, string s) => System.Windows.Automation.AutomationProperties.SetName(o, L.T(s));
    public static T With<T>(T o, Action<T> a) { a(o); return o; }

    // ---- looks -----------------------------------------------------------------------------

    private const string Styles = """
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
  <SolidColorBrush x:Key="Raised" Color="#2A3654"/><SolidColorBrush x:Key="Line" Color="#33415F"/><SolidColorBrush x:Key="Ink" Color="#EEF2F8"/><SolidColorBrush x:Key="Green" Color="#4CC38A"/>
  <Style x:Key="Focus"><Setter Property="Control.Template"><Setter.Value><ControlTemplate><Rectangle Margin="-3" RadiusX="10" RadiusY="10" Stroke="#EEF2F8" StrokeThickness="2"/></ControlTemplate></Setter.Value></Setter></Style>

  <Style TargetType="Button">
    <Setter Property="FocusVisualStyle" Value="{StaticResource Focus}"/><Setter Property="Cursor" Value="Hand"/><Setter Property="Padding" Value="16,9"/>
    <Setter Property="Background" Value="{StaticResource Raised}"/><Setter Property="Foreground" Value="{StaticResource Ink}"/><Setter Property="BorderThickness" Value="0"/><Setter Property="BorderBrush" Value="Transparent"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button">
      <Grid RenderTransformOrigin="0.5,0.5"><Grid.RenderTransform><ScaleTransform x:Name="Size"/></Grid.RenderTransform>
        <Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="8"/>
        <Border x:Name="Glow" Background="White" Opacity="0" CornerRadius="8"/>
        <ContentPresenter Margin="{TemplateBinding Padding}" HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" VerticalAlignment="Center"/></Grid>
      <ControlTemplate.Triggers>
        <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Glow" Property="Opacity" Value="0.06"/></Trigger>
        <Trigger Property="IsPressed" Value="True">
          <Trigger.EnterActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName="Size" Storyboard.TargetProperty="ScaleX" To="0.97" Duration="0:0:0.08"/><DoubleAnimation Storyboard.TargetName="Size" Storyboard.TargetProperty="ScaleY" To="0.97" Duration="0:0:0.08"/></Storyboard></BeginStoryboard></Trigger.EnterActions>
          <Trigger.ExitActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName="Size" Storyboard.TargetProperty="ScaleX" To="1" Duration="0:0:0.16"/><DoubleAnimation Storyboard.TargetName="Size" Storyboard.TargetProperty="ScaleY" To="1" Duration="0:0:0.16"/></Storyboard></BeginStoryboard></Trigger.ExitActions></Trigger>
        <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.4"/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style x:Key="Bare" TargetType="Button"><Setter Property="FocusVisualStyle" Value="{StaticResource Focus}"/><Setter Property="Cursor" Value="Hand"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Grid x:Name="G" Background="Transparent" RenderTransformOrigin="0.5,0.5"><Grid.RenderTransform><TranslateTransform x:Name="Up"/></Grid.RenderTransform><ContentPresenter/></Grid>
      <ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True">
        <Trigger.EnterActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName="Up" Storyboard.TargetProperty="Y" To="-4" Duration="0:0:0.16"><DoubleAnimation.EasingFunction><CubicEase EasingMode="EaseOut"/></DoubleAnimation.EasingFunction></DoubleAnimation></Storyboard></BeginStoryboard></Trigger.EnterActions>
        <Trigger.ExitActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName="Up" Storyboard.TargetProperty="Y" To="0" Duration="0:0:0.2"/></Storyboard></BeginStoryboard></Trigger.ExitActions></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
  <Style x:Key="Chrome" TargetType="Button"><Setter Property="Focusable" Value="False"/><Setter Property="Width" Value="46"/><Setter Property="Height" Value="34"/><Setter Property="Tag" Value="#26FFFFFF"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border x:Name="Bd" Background="Transparent"><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Border>
      <ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Bd" Property="Background" Value="#26FFFFFF"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>

  <Style TargetType="CheckBox">
    <Setter Property="FocusVisualStyle" Value="{StaticResource Focus}"/><Setter Property="Cursor" Value="Hand"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="CheckBox">
      <Grid Width="44" Height="26" Background="Transparent"><Border CornerRadius="13" Background="#33415F"/><Border x:Name="On" CornerRadius="13" Background="#4CC38A" Opacity="0"/>
        <Ellipse Width="20" Height="20" Fill="#FFFFFF" HorizontalAlignment="Left" Margin="3,0"><Ellipse.RenderTransform><TranslateTransform x:Name="Move"/></Ellipse.RenderTransform></Ellipse></Grid>
      <ControlTemplate.Triggers><Trigger Property="IsChecked" Value="True">
        <Trigger.EnterActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName="Move" Storyboard.TargetProperty="X" To="18" Duration="0:0:0.18"><DoubleAnimation.EasingFunction><CubicEase EasingMode="EaseOut"/></DoubleAnimation.EasingFunction></DoubleAnimation><DoubleAnimation Storyboard.TargetName="On" Storyboard.TargetProperty="Opacity" To="1" Duration="0:0:0.18"/></Storyboard></BeginStoryboard></Trigger.EnterActions>
        <Trigger.ExitActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName="Move" Storyboard.TargetProperty="X" To="0" Duration="0:0:0.18"><DoubleAnimation.EasingFunction><CubicEase EasingMode="EaseOut"/></DoubleAnimation.EasingFunction></DoubleAnimation><DoubleAnimation Storyboard.TargetName="On" Storyboard.TargetProperty="Opacity" To="0" Duration="0:0:0.18"/></Storyboard></BeginStoryboard></Trigger.ExitActions></Trigger></ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style x:Key="Segment" TargetType="RadioButton">
    <Setter Property="FocusVisualStyle" Value="{StaticResource Focus}"/><Setter Property="Cursor" Value="Hand"/><Setter Property="Foreground" Value="{StaticResource Ink}"/><Setter Property="FontSize" Value="13"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="RadioButton">
      <Border x:Name="Bd" Background="Transparent" CornerRadius="6" Padding="13,6"><ContentPresenter HorizontalAlignment="Center"/></Border>
      <ControlTemplate.Triggers><Trigger Property="IsChecked" Value="True"><Setter TargetName="Bd" Property="Background" Value="#EEF2F8"/><Setter Property="Foreground" Value="#141B2D"/><Setter Property="FontWeight" Value="SemiBold"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style x:Key="Blank" TargetType="RepeatButton"><Setter Property="Focusable" Value="False"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="RepeatButton"><Rectangle Fill="Transparent"/></ControlTemplate></Setter.Value></Setter></Style>

  <Style TargetType="Slider">
    <Setter Property="FocusVisualStyle" Value="{StaticResource Focus}"/><Setter Property="Height" Value="32"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Slider">
      <Grid Background="Transparent"><Border Height="4" CornerRadius="2" Background="#33415F" VerticalAlignment="Center"/>
        <Track x:Name="PART_Track">
          <Track.DecreaseRepeatButton><RepeatButton Command="Slider.DecreaseLarge" Focusable="False"><RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Grid Background="Transparent"><Border Height="4" CornerRadius="2" Background="#EEF2F8" VerticalAlignment="Center"/></Grid></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
          <Track.IncreaseRepeatButton><RepeatButton Command="Slider.IncreaseLarge" Style="{StaticResource Blank}"/></Track.IncreaseRepeatButton>
          <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType="Thumb"><Grid Width="22" Height="32" Cursor="Hand"><Ellipse Width="18" Height="18" Fill="White"/></Grid></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
        </Track></Grid>
      </ControlTemplate></Setter.Value></Setter>
    <Style.Triggers><Trigger Property="Orientation" Value="Vertical"><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Slider">
        <Grid Background="Transparent"><Border Width="4" CornerRadius="2" Background="#33415F" HorizontalAlignment="Center"/>
          <Track x:Name="PART_Track" Orientation="Vertical">
            <Track.DecreaseRepeatButton><RepeatButton Command="Slider.DecreaseLarge" Style="{StaticResource Blank}"/></Track.DecreaseRepeatButton>
            <Track.IncreaseRepeatButton><RepeatButton Command="Slider.IncreaseLarge" Style="{StaticResource Blank}"/></Track.IncreaseRepeatButton>
            <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType="Thumb"><Ellipse Width="22" Height="22" Fill="White" Cursor="Hand"/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></Grid></ControlTemplate></Setter.Value></Setter></Trigger></Style.Triggers>
  </Style>

  <Style TargetType="TextBox">
    <Setter Property="Background" Value="{StaticResource Raised}"/><Setter Property="Foreground" Value="{StaticResource Ink}"/><Setter Property="CaretBrush" Value="#EEF2F8"/><Setter Property="FontSize" Value="14"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="TextBox">
      <Border x:Name="Edge" Background="{TemplateBinding Background}" BorderBrush="Transparent" BorderThickness="1.5" CornerRadius="8" Padding="9,7"><ScrollViewer x:Name="PART_ContentHost"/></Border>
      <ControlTemplate.Triggers><Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Edge" Property="BorderBrush" Value="#EEF2F8"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style TargetType="ComboBoxItem">
    <Setter Property="Foreground" Value="{StaticResource Ink}"/><Setter Property="FontSize" Value="14"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ComboBoxItem"><Border x:Name="Bd" Background="Transparent" CornerRadius="6" Padding="12,8" Margin="5,1"><ContentPresenter/></Border>
      <ControlTemplate.Triggers><Trigger Property="IsHighlighted" Value="True"><Setter TargetName="Bd" Property="Background" Value="#3A4869"/></Trigger>
        <Trigger Property="IsSelected" Value="True"><Setter Property="FontWeight" Value="Bold"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style TargetType="ComboBox">
    <Setter Property="FocusVisualStyle" Value="{StaticResource Focus}"/><Setter Property="Foreground" Value="#EEF2F8"/><Setter Property="FontSize" Value="14"/><Setter Property="Height" Value="34"/><Setter Property="MaxDropDownHeight" Value="360"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ComboBox"><Grid>
      <ToggleButton Focusable="False" ClickMode="Press" Cursor="Hand" IsChecked="{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}"><ToggleButton.Template><ControlTemplate TargetType="ToggleButton">
        <Border x:Name="Bd" Background="#1C253B" CornerRadius="8"><Path Data="M0,0 L4.5,4.5 9,0" Stroke="#9AA7C2" StrokeThickness="1.7" StrokeStartLineCap="Round" StrokeEndLineCap="Round" HorizontalAlignment="Right" VerticalAlignment="Center" Margin="0,0,12,0"/></Border>
        <ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Bd" Property="Background" Value="#2A3654"/></Trigger></ControlTemplate.Triggers></ControlTemplate></ToggleButton.Template></ToggleButton>
      <ContentPresenter Content="{TemplateBinding SelectionBoxItem}" Margin="12,0,32,0" HorizontalAlignment="Left" VerticalAlignment="Center" IsHitTestVisible="False"/>
      <Popup x:Name="PART_Popup" IsOpen="{TemplateBinding IsDropDownOpen}" AllowsTransparency="True" Focusable="False" Placement="Bottom" VerticalOffset="2" PopupAnimation="Fade">
        <Border Margin="14" Background="#222D47" CornerRadius="10" Padding="0,5" MinWidth="{TemplateBinding ActualWidth}" MaxHeight="{TemplateBinding MaxDropDownHeight}"><Border.Effect><DropShadowEffect BlurRadius="22" ShadowDepth="5" Direction="270" Opacity="0.55"/></Border.Effect><ScrollViewer VerticalScrollBarVisibility="Auto"><ItemsPresenter/></ScrollViewer></Border></Popup>
    </Grid></ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style TargetType="ScrollBar">
    <Setter Property="Width" Value="9"/><Setter Property="Background" Value="Transparent"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ScrollBar"><Track x:Name="PART_Track" IsDirectionReversed="True">
      <Track.DecreaseRepeatButton><RepeatButton Command="ScrollBar.PageUpCommand" Style="{StaticResource Blank}"/></Track.DecreaseRepeatButton>
      <Track.IncreaseRepeatButton><RepeatButton Command="ScrollBar.PageDownCommand" Style="{StaticResource Blank}"/></Track.IncreaseRepeatButton>
      <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType="Thumb"><Border CornerRadius="3" Background="#4A5A80" Opacity="0.8" Margin="1,2"/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType="ToolTip"><Setter Property="Background" Value="#222D47"/><Setter Property="Foreground" Value="#EEF2F8"/><Setter Property="BorderBrush" Value="#33415F"/><Setter Property="Padding" Value="9,6"/></Style>
</ResourceDictionary>
""";
}

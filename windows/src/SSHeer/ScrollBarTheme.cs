using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace SSHeer;

/// <summary>Applies a slim, theme-aware scroll bar to every ScrollViewer and TextBox.</summary>
public static class ScrollBarTheme
{
    private static bool _dictionaryAdded;

    public static void Apply(Palette palette)
    {
        var app = Application.Current;
        if (app == null) return;

        app.Resources["ScrollThumbBrush"] = palette.Alpha(palette.TextTertiary, 0.65);
        app.Resources["ScrollThumbHoverBrush"] = palette.Alpha(palette.Accent, 0.72);
        app.Resources["ScrollThumbDragBrush"] = palette.Alpha(palette.Accent, 0.95);

        if (_dictionaryAdded) return;
        try
        {
            var dictionary = (ResourceDictionary)XamlReader.Parse(Xaml);
            app.Resources.MergedDictionaries.Add(dictionary);
            _dictionaryAdded = true;
        }
        catch (Exception error)
        {
            Debug.WriteLine($"Could not apply the custom scroll bar: {error}");
        }
    }

    private const string Xaml = """
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
  <Style x:Key="ScrollBarPageButtonStyle" TargetType="{x:Type RepeatButton}">
    <Setter Property="Focusable" Value="False"/>
    <Setter Property="IsTabStop" Value="False"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="{x:Type RepeatButton}">
          <Border Background="Transparent"/>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style x:Key="ScrollBarThumbStyle" TargetType="{x:Type Thumb}">
    <Setter Property="Focusable" Value="False"/>
    <Setter Property="IsTabStop" Value="False"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="{x:Type Thumb}">
          <Border x:Name="ThumbBorder"
                  Margin="3"
                  CornerRadius="3"
                  Background="{DynamicResource ScrollThumbBrush}"/>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="ThumbBorder" Property="Background" Value="{DynamicResource ScrollThumbHoverBrush}"/>
            </Trigger>
            <Trigger Property="IsDragging" Value="True">
              <Setter TargetName="ThumbBorder" Property="Background" Value="{DynamicResource ScrollThumbDragBrush}"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType="{x:Type ScrollBar}">
    <Setter Property="Background" Value="Transparent"/>
    <Setter Property="Width" Value="12"/>
    <Setter Property="MinWidth" Value="12"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="{x:Type ScrollBar}">
          <Grid Background="Transparent">
            <Track x:Name="PART_Track" IsDirectionReversed="True" Orientation="{TemplateBinding Orientation}">
              <Track.DecreaseRepeatButton>
                <RepeatButton Style="{StaticResource ScrollBarPageButtonStyle}"
                              Command="{x:Static ScrollBar.PageUpCommand}"
                              CommandTarget="{Binding RelativeSource={RelativeSource TemplatedParent}}"/>
              </Track.DecreaseRepeatButton>
              <Track.Thumb>
                <Thumb Style="{StaticResource ScrollBarThumbStyle}" MinHeight="30"/>
              </Track.Thumb>
              <Track.IncreaseRepeatButton>
                <RepeatButton Style="{StaticResource ScrollBarPageButtonStyle}"
                              Command="{x:Static ScrollBar.PageDownCommand}"
                              CommandTarget="{Binding RelativeSource={RelativeSource TemplatedParent}}"/>
              </Track.IncreaseRepeatButton>
            </Track>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="Orientation" Value="Horizontal">
              <Setter TargetName="PART_Track" Property="IsDirectionReversed" Value="False"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
    <Style.Triggers>
      <Trigger Property="Orientation" Value="Horizontal">
        <Setter Property="Width" Value="Auto"/>
        <Setter Property="MinWidth" Value="0"/>
        <Setter Property="Height" Value="12"/>
        <Setter Property="MinHeight" Value="12"/>
      </Trigger>
    </Style.Triggers>
  </Style>
</ResourceDictionary>
""";
}

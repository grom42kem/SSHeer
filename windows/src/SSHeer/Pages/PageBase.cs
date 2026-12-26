using System.Windows;
using System.Windows.Controls;
using SSHeer.Core;

namespace SSHeer.Pages;

public abstract class PageBase : UserControl
{
    protected AppModel Model { get; }
    protected Palette P { get; }

    protected PageBase(AppModel model, Palette palette)
    {
        Model = model;
        P = palette;
        Background = System.Windows.Media.Brushes.Transparent;
    }

    public abstract void Refresh();

    public virtual void RefreshStats()
    {
    }

    protected FrameworkElement PageHeader(string title, string subtitle, FrameworkElement? right = null)
    {
        var left = new StackPanel();
        left.Children.Add(Ui.Text(L10n.T(title), 30, FontWeights.Bold, P.TextPrimaryBrush, Ui.DisplayFont));
        var sub = Ui.Text(L10n.T(subtitle), 13.5, FontWeights.Normal, P.TextSecondaryBrush, wrap: true,
            lineHeight: 19);
        sub.Margin = new Thickness(0, 6, 0, 0);
        left.Children.Add(sub);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(left, 0);
        grid.Children.Add(left);
        if (right != null)
        {
            right.VerticalAlignment = VerticalAlignment.Top;
            right.Margin = new Thickness(12, 6, 0, 0);
            Grid.SetColumn(right, 1);
            grid.Children.Add(right);
        }
        return grid;
    }

    protected ScrollViewer PageScroll(UIElement content, double top = 28)
    {
        return new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = new Border
            {
                Padding = new Thickness(30, top, 30, 30),
                Child = content,
            },
        };
    }
}

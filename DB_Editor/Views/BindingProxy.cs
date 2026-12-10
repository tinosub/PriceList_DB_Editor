using System.Windows;

namespace PriceListTool.Views;

/// <summary>DataGrid 열 헤더처럼 DataContext를 물려받지 못하는 곳에서 ViewModel에 바인딩하기 위한 프록시</summary>
public class BindingProxy : Freezable
{
    protected override Freezable CreateInstanceCore() => new BindingProxy();

    public object? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    public static readonly DependencyProperty DataProperty =
        DependencyProperty.Register(nameof(Data), typeof(object), typeof(BindingProxy), new UIPropertyMetadata(null));
}

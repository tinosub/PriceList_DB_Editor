using System.Runtime.CompilerServices;
using System.Windows;

namespace PriceListTool.Views;

/// <summary>팝업 도우미: 모든 팝업은 단독 포커스(모달) 없이 뜬다.</summary>
public static class PopupHelper
{
    private static int _open;
    private static readonly ConditionalWeakTable<Window, StrongBox<bool>> Results = new();

    /// <summary>결과가 필요 없는 비모달 팝업: 메인창 포커스/기능을 유지한 채 여러 개를 겹치지 않게 띄운다.</summary>
    public static void ShowModeless(Window w)
    {
        var owner = Application.Current.MainWindow;
        if (owner != null && !ReferenceEquals(owner, w)) w.Owner = owner;

        var n = _open++;
        w.Closed += (_, _) => _open = Math.Max(0, _open - 1);
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        w.Loaded += (_, _) =>
        {
            double baseLeft, baseTop, baseW, baseH;
            if (owner != null && owner.WindowState == WindowState.Normal)
            {
                baseLeft = owner.Left; baseTop = owner.Top; baseW = owner.ActualWidth; baseH = owner.ActualHeight;
            }
            else
            {
                var wa = SystemParameters.WorkArea;
                baseLeft = wa.Left; baseTop = wa.Top; baseW = wa.Width; baseH = wa.Height;
            }
            var off = (n % 6) * 30;
            w.Left = Math.Max(0, baseLeft + (baseW - w.ActualWidth) / 2 + off);
            w.Top = Math.Max(0, baseTop + (baseH - w.ActualHeight) / 2 + off);
        };
        w.Show(); // ShowDialog 아님 -> 메인창 계속 사용 가능
    }

    /// <summary>입력창용 비모달 표시. 창이 닫히면 결과(true/false, X로 닫으면 null)를 돌려준다.
    /// 기다리는 동안에도 메인창과 다른 팝업을 계속 쓸 수 있다.</summary>
    public static Task<bool?> ShowAsync(Window w)
    {
        var tcs = new TaskCompletionSource<bool?>();
        w.Closed += (_, _) =>
            tcs.TrySetResult(Results.TryGetValue(w, out var r) ? (bool?)r.Value : null);
        w.Show();
        return tcs.Task;
    }

    /// <summary>ShowDialog 시절의 'DialogResult = x' 대체 (비모달 창에서는 DialogResult를 쓸 수 없음)</summary>
    public static void Finish(Window w, bool result)
    {
        Results.AddOrUpdate(w, new StrongBox<bool>(result));
        w.Close();
    }
}

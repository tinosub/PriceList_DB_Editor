using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.Input;
using PriceListTool.Data;
using PriceListTool.Models;

namespace PriceListTool.Views;

public class GroupTypeOption
{
    public string Key { get; init; } = "";
    public string Label { get; init; } = "";

    public static IReadOnlyList<GroupTypeOption> All { get; } = new List<GroupTypeOption>
    {
        new() { Key = GroupTypes.Equipment, Label = "장비형 (장비/포함 부품)" },
        new() { Key = GroupTypes.Cantilever, Label = "캔틸레버형" },
        new() { Key = GroupTypes.Sample, Label = "샘플형" }
    };
}

public class GroupEditRow
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string GroupType { get; set; } = GroupTypes.Equipment;
    public string OriginalType { get; set; } = GroupTypes.Equipment;
    public int EquipmentCount { get; set; }
    public int PartCount { get; set; }
}

public partial class EquipmentGroupEditWindow : Window
{
    private readonly Func<PriceListContext> _factory;
    private readonly ObservableCollection<GroupEditRow> _rows = new();
    private readonly List<int> _deletedIds = new();

    public EquipmentGroupEditWindow(Func<PriceListContext> factory)
    {
        InitializeComponent();
        _factory = factory;

        using var ctx = _factory();
        var groups = ctx.EquipmentGroups.OrderBy(g => g.SortOrder).ThenBy(g => g.Id).ToList();
        var eqCounts = ctx.Equipments.Where(e => e.GroupId != null)
            .GroupBy(e => e.GroupId!.Value).Select(g => new { g.Key, C = g.Count() })
            .ToDictionary(x => x.Key, x => x.C);
        var partCounts = ctx.Parts.Where(p => p.GroupId != null)
            .GroupBy(p => p.GroupId!.Value).Select(g => new { g.Key, C = g.Count() })
            .ToDictionary(x => x.Key, x => x.C);

        foreach (var g in groups)
            _rows.Add(new GroupEditRow
            {
                Id = g.Id, Name = g.Name, GroupType = g.GroupType, OriginalType = g.GroupType,
                EquipmentCount = eqCounts.GetValueOrDefault(g.Id),
                PartCount = partCounts.GetValueOrDefault(g.Id)
            });
        Grid.ItemsSource = _rows;
        RowDragReorder.SetDropCommand(Grid, new RelayCommand<RowDropRequest>(OnRowDrop));
    }

    /// <summary>'행변경' 버튼을 끌어서 놓았을 때: Dragged 행을 Target 행의 앞/뒤로 이동</summary>
    private void OnRowDrop(RowDropRequest? req)
    {
        if (req == null || req.Dragged is not GroupEditRow dragged || req.Target is not GroupEditRow target) return;
        if (ReferenceEquals(dragged, target)) return;
        if (!req.IsDefaultOrder)
        {
            MessageBox.Show("열 정렬이 적용된 상태에서는 행 위치를 바꿀 수 없습니다.\n열 제목 ▾ 의 '정렬 해제' 후 다시 시도하세요.",
                "확인 필요", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        Commit();
        var from = _rows.IndexOf(dragged);
        var to = _rows.IndexOf(target);
        if (from < 0 || to < 0) return;
        var newIdx = req.After ? to + 1 : to;
        if (from < newIdx) newIdx--;
        if (newIdx == from) return;
        _rows.Move(from, newIdx);
        Grid.SelectedItem = dragged;
    }

    private void Commit()
    {
        Grid.CommitEdit(DataGridEditingUnit.Cell, true);
        Grid.CommitEdit(DataGridEditingUnit.Row, true);
    }

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        Commit();
        var row = new GroupEditRow { Name = "새 그룹", GroupType = GroupTypes.Equipment, OriginalType = GroupTypes.Equipment };
        _rows.Add(row);
        Grid.SelectedItem = row;
        Grid.ScrollIntoView(row);
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        Commit();
        if (Grid.SelectedItem is not GroupEditRow row) return;
        if (row.Id != 0 && (row.EquipmentCount > 0 || row.PartCount > 0))
        {
            MessageBox.Show($"'{row.Name}' 그룹에는 장비 {row.EquipmentCount}개, 부품 {row.PartCount}개가 있어 삭제할 수 없습니다.",
                "삭제 불가", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (MessageBox.Show($"그룹 '{row.Name}'을(를) 삭제할까요? ('저장 후 닫기'를 눌러야 반영됩니다)", "삭제 확인",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        if (row.Id != 0) _deletedIds.Add(row.Id);
        _rows.Remove(row);
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        Commit();
        var names = _rows.Select(r => r.Name.Trim()).ToList();
        if (names.Any(string.IsNullOrEmpty))
        {
            MessageBox.Show("그룹명이 비어 있는 행이 있습니다.", "확인 필요", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count)
        {
            MessageBox.Show("같은 이름의 그룹이 있습니다.", "확인 필요", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (names.Any(n => n == "전체"))
        {
            MessageBox.Show("'전체'는 예약된 이름이라 그룹명으로 쓸 수 없습니다.", "확인 필요",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var typeChanged = _rows.FirstOrDefault(r => r.Id != 0 && r.GroupType != r.OriginalType &&
                                                    (r.EquipmentCount > 0 || r.PartCount > 0));
        if (typeChanged != null)
        {
            MessageBox.Show($"'{typeChanged.Name}' 그룹에는 장비/부품이 있어 유형을 바꿀 수 없습니다.", "확인 필요",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            using var ctx = _factory();
            var existing = ctx.EquipmentGroups.ToList();

            // 1단계: 삭제 + 기존 이름을 임시값으로 (이름 맞바꿈 시 UNIQUE 충돌 방지)
            foreach (var id in _deletedIds)
            {
                var g = existing.FirstOrDefault(x => x.Id == id);
                if (g != null) ctx.EquipmentGroups.Remove(g);
            }
            foreach (var r in _rows.Where(r => r.Id != 0))
            {
                var g = existing.First(x => x.Id == r.Id);
                g.Name = "__tmp_" + g.Id;
            }
            ctx.SaveChanges();

            // 2단계: 최종 이름/순서/유형 반영 + 신규 추가
            for (int i = 0; i < _rows.Count; i++)
            {
                var r = _rows[i];
                var name = r.Name.Trim();
                if (r.Id == 0)
                {
                    ctx.EquipmentGroups.Add(new EquipmentGroup { Name = name, SortOrder = i, GroupType = r.GroupType });
                }
                else
                {
                    var g = existing.First(x => x.Id == r.Id);
                    g.Name = name;
                    g.SortOrder = i;
                    g.GroupType = r.GroupType;
                }
            }
            ctx.SaveChanges();
            PopupHelper.Finish(this, true);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"저장 중 오류: {ex.Message}", "오류", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnCancel(object sender, RoutedEventArgs e) => PopupHelper.Finish(this, false);
}

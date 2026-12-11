using AFMSpecificationTool.Models;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace AFMSpecificationTool;

public partial class NoteWindow : Window
{
    private readonly ObservableCollection<NoteAttachment> _attachments;
    private bool _loading;

    public string NoteContent
    {
        get
        {
            var range = new TextRange(NoteEditor.Document.ContentStart, NoteEditor.Document.ContentEnd);
            using var stream = new MemoryStream();
            range.Save(stream, DataFormats.Xaml);
            return System.Text.Encoding.UTF8.GetString(stream.ToArray());
        }
    }

    public NoteWindow(string content, ObservableCollection<NoteAttachment> attachments)
    {
        InitializeComponent();
        _attachments = attachments;
        AttachmentList.ItemsSource = _attachments;
        SetNote(content, attachments);
    }

    public void SetNote(string content, ObservableCollection<NoteAttachment> attachments)
    {
        _loading = true;
        NoteEditor.Document = new FlowDocument { FontSize = 11 };
        if (!string.IsNullOrWhiteSpace(content))
        {
            try
            {
                using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(content));
                new TextRange(NoteEditor.Document.ContentStart, NoteEditor.Document.ContentEnd)
                    .Load(stream, DataFormats.Xaml);
            }
            catch
            {
                NoteEditor.Document = new FlowDocument(new Paragraph(new Run(content))) { FontSize = 11 };
            }
        }
        if (NoteEditor.Document.Blocks.Count == 0)
            NoteEditor.Document.Blocks.Add(new Paragraph());
        _loading = false;
        RefreshLineCount();
    }

    private void RefreshLineCount()
    {
        var text = new TextRange(NoteEditor.Document.ContentStart, NoteEditor.Document.ContentEnd).Text;
        LineCountText.Text = $"Line {Math.Max(1, text.Count(c => c == '\n'))}";
    }

    private void ApplySelection(DependencyProperty property, object value)
    {
        if (!NoteEditor.Selection.IsEmpty)
            NoteEditor.Selection.ApplyPropertyValue(property, value);
        else
            NoteEditor.Focus();
    }

    private void Bold_Click(object sender, RoutedEventArgs e) =>
        ApplySelection(TextElement.FontWeightProperty, NoteEditor.Selection.GetPropertyValue(TextElement.FontWeightProperty) is FontWeight weight && weight == FontWeights.Bold ? FontWeights.Normal : FontWeights.Bold);

    private void Italic_Click(object sender, RoutedEventArgs e) =>
        ApplySelection(TextElement.FontStyleProperty, NoteEditor.Selection.GetPropertyValue(TextElement.FontStyleProperty) is FontStyle style && style == FontStyles.Italic ? FontStyles.Normal : FontStyles.Italic);

    private void Strike_Click(object sender, RoutedEventArgs e) =>
        ToggleDecoration(TextDecorations.Strikethrough);

    private void Underline_Click(object sender, RoutedEventArgs e) =>
        ToggleDecoration(TextDecorations.Underline);

    private void ToggleDecoration(TextDecorationCollection decoration)
    {
        if (NoteEditor.Selection.IsEmpty) return;
        var current = NoteEditor.Selection.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection;
        var isActive = current is not null && current.Any(item => decoration.Any(target => item.Location == target.Location));
        NoteEditor.Selection.ApplyPropertyValue(Inline.TextDecorationsProperty, isActive ? new TextDecorationCollection() : decoration);
    }

    private void FontSmaller_Click(object sender, RoutedEventArgs e) => ScaleSelectedText(0.9);

    private void FontLarger_Click(object sender, RoutedEventArgs e) => ScaleSelectedText(1.1);

    private void ScaleSelectedText(double scale)
    {
        var selection = NoteEditor.Selection;
        if (selection.IsEmpty) return;

        var start = selection.Start;
        var end = selection.End;
        var position = start;

        while (position is not null && position.CompareTo(end) < 0)
        {
            var context = position.GetPointerContext(LogicalDirection.Forward);
            if (context == TextPointerContext.Text)
            {
                var text = position.GetTextInRun(LogicalDirection.Forward);
                if (text.Length == 0) break;

                var next = position.GetPositionAtOffset(text.Length, LogicalDirection.Forward);
                if (next is null || next.CompareTo(end) > 0) next = end;

                var currentSize = position.GetPropertyValue(TextElement.FontSizeProperty);
                var baseSize = currentSize is double size ? size : 11.0;
                var adjustedSize = Math.Clamp(baseSize * scale, 6.0, 96.0);
                new TextRange(position, next).ApplyPropertyValue(TextElement.FontSizeProperty, adjustedSize);
                position = next;
            }
            else
            {
                var next = position.GetNextContextPosition(LogicalDirection.Forward);
                if (next is null || next.CompareTo(end) > 0) break;
                position = next;
            }
        }

        NoteEditor.Selection.Select(start, end);
        NoteEditor.Focus();
    }

    private void TextColorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TextColorCombo.SelectedItem is not ComboBoxItem item || item.Tag is not string color) return;
        ApplySelection(TextElement.ForegroundProperty, new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)));
        TextColorCombo.SelectedIndex = -1;
        NoteEditor.Focus();
    }

    private void HighlightColorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (HighlightColorCombo.SelectedItem is not ComboBoxItem item || item.Tag is not string color) return;
        ApplySelection(TextElement.BackgroundProperty, color == "Transparent" ? Brushes.Transparent : new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)));
        HighlightColorCombo.SelectedIndex = -1;
        NoteEditor.Focus();
    }

    private void Bullet_Click(object sender, RoutedEventArgs e)
    {
        var selection = NoteEditor.Selection;
        var start = GetParagraph(selection.Start) ?? GetParagraph(NoteEditor.CaretPosition);
        if (start is null) return;
        var list = (start.Parent as ListItem)?.Parent as List;
        if (list is not null)
        {
            var nextSibling = list.NextBlock;
            var paragraphs = list.ListItems
                .SelectMany(item => item.Blocks.OfType<Paragraph>().Select(paragraph => (Item: item, Paragraph: paragraph)))
                .ToList();

            NoteEditor.Document.Blocks.Remove(list);
            foreach (var entry in paragraphs)
            {
                entry.Item.Blocks.Remove(entry.Paragraph);
                if (nextSibling is not null)
                    NoteEditor.Document.Blocks.InsertBefore(nextSibling, entry.Paragraph);
                else
                    NoteEditor.Document.Blocks.Add(entry.Paragraph);
            }
            return;
        }

        var selectedParagraphs = new List<Paragraph>();
        var current = GetParagraph(selection.Start) ?? start;
        var last = GetParagraph(selection.End) ?? current;
        var collecting = false;
        foreach (var block in NoteEditor.Document.Blocks)
        {
            if (block is not Paragraph paragraph) continue;
            if (paragraph == current) collecting = true;
            if (collecting) selectedParagraphs.Add(paragraph);
            if (paragraph == last && collecting) break;
        }
        if (selectedParagraphs.Count == 0) selectedParagraphs.Add(start);

        var nextBlock = selectedParagraphs[^1].NextBlock;
        var bulletList = new List { MarkerStyle = TextMarkerStyle.Disc };
        foreach (var paragraph in selectedParagraphs)
        {
            NoteEditor.Document.Blocks.Remove(paragraph);
            bulletList.ListItems.Add(new ListItem(paragraph));
        }

        if (nextBlock is not null)
            NoteEditor.Document.Blocks.InsertBefore(nextBlock, bulletList);
        else
            NoteEditor.Document.Blocks.Add(bulletList);
    }

    private static Paragraph? GetParagraph(TextPointer pointer)
    {
        DependencyObject? current = pointer.Parent;
        while (current is not null && current is not Paragraph)
            current = LogicalTreeHelper.GetParent(current);
        return current as Paragraph;
    }

    private void Link_Click(object sender, RoutedEventArgs e)
    {
        var selectedText = NoteEditor.Selection.Text;
        var url = PromptForText("Insert Link", "URL:", "https://");
        if (string.IsNullOrWhiteSpace(url)) return;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            MessageBox.Show("Enter a valid HTTP or HTTPS URL.", "Link", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var paragraph = GetParagraph(NoteEditor.Selection.Start) ?? GetParagraph(NoteEditor.CaretPosition);
        if (paragraph is null) return;
        if (!NoteEditor.Selection.IsEmpty) NoteEditor.Selection.Text = "";
        var hyperlink = new Hyperlink(new Run(string.IsNullOrWhiteSpace(selectedText) ? url : selectedText)) { NavigateUri = uri };
        hyperlink.RequestNavigate += (_, args) => Process.Start(new ProcessStartInfo(args.Uri.AbsoluteUri) { UseShellExecute = true });
        paragraph.Inlines.Add(hyperlink);
        NoteEditor.CaretPosition = hyperlink.ElementEnd;
        NoteEditor.Focus();
    }

    private static string? PromptForText(string title, string label, string initialValue)
    {
        var dialog = new Window
        {
            Title = title, Width = 420, Height = 135, FontSize = 11,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize, Owner = Application.Current.MainWindow,
            WindowStyle = WindowStyle.ToolWindow
        };
        var panel = new DockPanel { Margin = new Thickness(10) };
        var input = new TextBox { Text = initialValue, FontSize = 11, Margin = new Thickness(0, 5, 0, 10), Height = 26 };
        DockPanel.SetDock(input, Dock.Top);
        panel.Children.Add(input);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = "Insert", FontSize = 11, IsDefault = true, Width = 70, Margin = new Thickness(4) };
        var cancel = new Button { Content = "Cancel", FontSize = 11, IsCancel = true, Width = 70, Margin = new Thickness(4) };
        buttons.Children.Add(ok); buttons.Children.Add(cancel);
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);
        dialog.Content = panel;
        ok.Click += (_, _) => dialog.DialogResult = true;
        return dialog.ShowDialog() == true ? input.Text.Trim() : null;
    }

    private void AddAttachment_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Select Files to Attach", Filter = "All Files (*.*)|*.*", Multiselect = true };
        if (dialog.ShowDialog(this) != true) return;
        foreach (var path in dialog.FileNames)
            _attachments.Add(new NoteAttachment { FileName = Path.GetFileName(path), LocalPath = path });
    }

    private void RemoveAttachment_Click(object sender, RoutedEventArgs e)
    {
        if (AttachmentList.SelectedItem is NoteAttachment attachment)
            _attachments.Remove(attachment);
    }

    private void AttachmentList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (AttachmentList.SelectedItem is not NoteAttachment attachment) return;
        if (!File.Exists(attachment.LocalPath))
        {
            MessageBox.Show("The attachment could not be found. Check the attachments folder associated with the project file.", "Attachment", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        Process.Start(new ProcessStartInfo(attachment.LocalPath) { UseShellExecute = true });
    }

    private void Hide_Click(object sender, RoutedEventArgs e) => Hide();

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        e.Cancel = true;
        Hide();
    }
}
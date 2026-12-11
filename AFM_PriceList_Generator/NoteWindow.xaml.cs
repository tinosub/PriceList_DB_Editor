using AFMSpecificationTool.Models;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AFMSpecificationTool;

public partial class NoteWindow : Window
{
    private readonly ObservableCollection<NoteAttachment> _attachments;
    private double _fontSize = 11;
    private bool _loading;

    public string MarkdownText => MarkdownEditor.Text;

    public NoteWindow(string markdown, ObservableCollection<NoteAttachment> attachments)
    {
        InitializeComponent();
        _attachments = attachments;
        AttachmentList.ItemsSource = _attachments;
        SetNote(markdown, attachments);
    }

    public void SetNote(string markdown, ObservableCollection<NoteAttachment> attachments)
    {
        _loading = true;
        MarkdownEditor.Text = markdown;
        _loading = false;
        RefreshLineCount();
    }

    private void MarkdownEditor_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_loading) RefreshLineCount();
    }

    private void RefreshLineCount() => LineCountText.Text = $"Line {Math.Max(1, MarkdownEditor.LineCount)}";

    private void FontSmaller_Click(object sender, RoutedEventArgs e) => ChangeFontSize(-1);
    private void FontLarger_Click(object sender, RoutedEventArgs e) => ChangeFontSize(1);

    private void ChangeFontSize(double delta)
    {
        _fontSize = Math.Clamp(_fontSize + delta, 8, 32);
        MarkdownEditor.FontSize = _fontSize;
        FontSizeText.Text = _fontSize.ToString("0");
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

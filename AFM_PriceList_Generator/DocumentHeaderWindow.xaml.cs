using System.Windows;

namespace AFMSpecificationTool;

public partial class DocumentHeaderWindow : Window
{
    public event EventHandler? Confirmed;

    public string Customer => CustomerBox.Text.Trim();
    public bool IncludeCustomer => IncludeCustomerCheck.IsChecked == true;
    public string Project => ProjectBox.Text.Trim();
    public bool IncludeProject => IncludeProjectCheck.IsChecked == true;
    public string ReferenceNo => ReferenceBox.Text.Trim();
    public bool IncludeReferenceNo => IncludeReferenceCheck.IsChecked == true;
    public string PreparedBy => PreparedByBox.Text.Trim();
    public bool IncludePreparedBy => IncludePreparedByCheck.IsChecked == true;

    public DocumentHeaderWindow()
    {
        InitializeComponent();
    }

    public void SetValues(
        string customer, bool includeCustomer,
        string project, bool includeProject,
        string referenceNo, bool includeReferenceNo,
        string preparedBy, bool includePreparedBy)
    {
        CustomerBox.Text = customer;
        IncludeCustomerCheck.IsChecked = includeCustomer;
        ProjectBox.Text = project;
        IncludeProjectCheck.IsChecked = includeProject;
        ReferenceBox.Text = referenceNo;
        IncludeReferenceCheck.IsChecked = includeReferenceNo;
        PreparedByBox.Text = preparedBy;
        IncludePreparedByCheck.IsChecked = includePreparedBy;
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        Confirmed?.Invoke(this, EventArgs.Empty);
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
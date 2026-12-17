using Microsoft.Data.SqlClient;

namespace BuildingStore;

internal static class ShopUi
{
    public static readonly Color Canvas = Color.FromArgb(244, 246, 242);
    public static readonly Color Paper = Color.White;
    public static readonly Color Accent = Color.FromArgb(49, 85, 66);
    public static readonly Color Ink = Color.FromArgb(42, 50, 45);
    public static readonly Color Muted = Color.FromArgb(87, 100, 92);
    public static readonly Color Tint = Color.FromArgb(229, 237, 228);

    public static void Theme(Form form)
    {
        form.BackColor = Canvas;
        form.ForeColor = Ink;
        form.Font = new Font("Segoe UI", 10);
    }

    public static Label Label(string value, float size = 10, bool bold = false) => new()
    {
        Text = value, AutoSize = true, ForeColor = Ink,
        Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular)
    };

    public static Button Button(string value, bool primary = false)
    {
        var button = new Button { Text = value, AutoSize = true, MinimumSize = new Size(86, 34),
            Padding = new Padding(7, 0, 7, 0), FlatStyle = FlatStyle.Flat,
            ForeColor = primary ? Color.White : Ink, BackColor = primary ? Accent : Paper };
        button.FlatAppearance.BorderColor = primary ? Accent : Color.Silver;
        if (primary)
        {
            button.EnabledChanged += (_, _) =>
            {
                button.BackColor = button.Enabled ? Accent : Tint;
                button.FlatAppearance.BorderColor = button.Enabled ? Accent : Color.Silver;
            };
        }
        return button;
    }

    public static FlowLayoutPanel ButtonRow(bool right) => new()
    {
        Dock = DockStyle.Fill, AutoSize = true, WrapContents = false,
        FlowDirection = right ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
        Margin = new Padding(0, 4, 0, 5)
    };

    public static TableLayoutPanel Layout(int rows)
    {
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = rows, ColumnCount = 1 };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var index = 0; index < rows; index++) table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        return table;
    }

    public static DataGridView Grid(string name, params (string Title, string Field, string Format, float Weight)[] columns)
    {
        var grid = new DataGridView { Name = name, Dock = DockStyle.Fill, BackgroundColor = Paper, ReadOnly = true,
            AutoGenerateColumns = false, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            MultiSelect = false, RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            EnableHeadersVisualStyles = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal, GridColor = Color.Gainsboro };
        grid.ColumnHeadersDefaultCellStyle.BackColor = Tint;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Ink;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Tint;
        grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Ink;
        grid.ColumnHeadersHeight = 32;
        grid.DefaultCellStyle.SelectionBackColor = Accent;
        grid.DefaultCellStyle.SelectionForeColor = Color.White;
        grid.RowTemplate.Height = 36;
        foreach (var column in columns)
        {
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = column.Title, DataPropertyName = column.Field,
                FillWeight = column.Weight, SortMode = DataGridViewColumnSortMode.NotSortable,
                DefaultCellStyle = new DataGridViewCellStyle { Format = column.Format } });
        }
        return grid;
    }

    public static string DataError(SqlException error) => error.Number switch
    {
        >= 51011 and <= 51017 => error.Message,
        _ => "База данных недоступна. Проверьте экземпляр SQL Server и файл settings.json."
    };
}

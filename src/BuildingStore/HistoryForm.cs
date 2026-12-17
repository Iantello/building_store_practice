using Microsoft.Data.SqlClient;

namespace BuildingStore;

internal sealed class HistoryForm : Form
{
    private readonly StoreData data;
    private readonly TextBox number = new() { Name = "number", Width = 170, MaxLength = 10, PlaceholderText = "Номер покупки" };
    private readonly Label status = ShopUi.Label("");
    private readonly DataGridView history = ShopUi.Grid("history",
        ("№", nameof(Receipt.Id), "00000", 55), ("Дата", nameof(Receipt.SoldAt), "dd.MM HH:mm", 104),
        ("Оплата", nameof(Receipt.PaidWith), "", 85), ("Позиций", nameof(Receipt.Lines), "", 62),
        ("Сумма, руб.", nameof(Receipt.Total), "N2", 105));
    private readonly DataGridView lines = ShopUi.Grid("lines",
        ("Товар", nameof(ReceiptLine.Name), "", 156), ("Кол-во", nameof(ReceiptLine.Quantity), "0.###", 55),
        ("Ед.", nameof(ReceiptLine.Unit), "", 38), ("Цена, руб.", nameof(ReceiptLine.UnitPrice), "N2", 75),
        ("Сумма, руб.", nameof(ReceiptLine.Total), "N2", 82));

    public HistoryForm(StoreData data)
    {
        this.data = data;
        Text = "История покупок";
        Size = new Size(1070, 510);
        MinimumSize = new Size(890, 390);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        ShopUi.Theme(this);

        var root = ShopUi.Layout(3);
        root.Padding = new Padding(12);
        root.RowStyles[1] = new RowStyle(SizeType.Percent, 100);
        var toolbar = ShopUi.ButtonRow(false);
        var find = ShopUi.Button("Найти");
        var reset = ShopUi.Button("Показать все");
        find.Click += (_, _) => Reload();
        reset.Click += (_, _) => { number.Clear(); Reload(); };
        toolbar.Controls.AddRange([number, find, reset]);
        root.Controls.Add(toolbar, 0, 0);

        var columns = new TableLayoutPanel { ColumnCount = 2, RowCount = 2, Dock = DockStyle.Fill };
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));
        columns.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        columns.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        columns.Controls.Add(ShopUi.Label("Покупки", 12, true), 0, 0);
        columns.Controls.Add(ShopUi.Label("Состав покупки", 12, true), 1, 0);
        columns.Controls.Add(history, 0, 1);
        columns.Controls.Add(lines, 1, 1);
        root.Controls.Add(columns, 0, 1);
        root.Controls.Add(status, 0, 2);
        Controls.Add(root);
        history.SelectionChanged += (_, _) => ReadLines();
        AcceptButton = find;
        Shown += (_, _) => Reload();
    }

    private void Reload()
    {
        int? filter = null;
        if (!string.IsNullOrWhiteSpace(number.Text))
        {
            if (!int.TryParse(number.Text.Trim(), out var id) || id <= 0)
            {
                status.Text = "Введите положительный номер покупки.";
                return;
            }
            filter = id;
        }
        try
        {
            var receipts = data.Receipts(filter);
            status.Text = receipts.Count == 0 ? "Покупки не найдены." : $"Записей: {receipts.Count}";
            history.DataSource = receipts;
            ReadLines();
        }
        catch (SqlException exception) { status.Text = ShopUi.DataError(exception); }
    }

    private void ReadLines()
    {
        try
        {
            lines.DataSource = history.CurrentRow?.DataBoundItem is Receipt record
                ? data.ReceiptLines(record.Id) : new List<ReceiptLine>();
        }
        catch (SqlException error) { status.Text = ShopUi.DataError(error); }
    }
}

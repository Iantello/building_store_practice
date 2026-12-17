using Microsoft.Data.SqlClient;

namespace BuildingStore;

internal sealed class StoreForm : Form
{
    private readonly StoreData data;
    private readonly Dictionary<int, CartLine> cart = [];
    private Guid? pendingRequest;
    private readonly TextBox search = new() { Name = "search", Width = 165, MaxLength = 100, PlaceholderText = "Название или артикул" };
    private readonly ComboBox category = new() { Name = "category", Width = 160, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckBox inStock = new() { Name = "inStock", Text = "В наличии", AutoSize = true, Margin = new(7, 9, 4, 0) };
    private readonly DataGridView catalog = ShopUi.Grid("catalog",
        ("Артикул", nameof(Product.Article), "", 76), ("Товар", nameof(Product.Name), "", 180),
        ("Ед.", nameof(Product.Unit), "", 36), ("Цена, руб.", nameof(Product.UnitPrice), "N2", 73),
        ("Остаток", nameof(Product.Stock), "0.###", 73));
    private readonly DataGridView basket = ShopUi.Grid("cart",
        ("Товар", nameof(CartLine.Name), "", 147), ("Кол-во", nameof(CartLine.Quantity), "0.###", 59),
        ("Ед.", nameof(CartLine.Unit), "", 41), ("Сумма, руб.", nameof(CartLine.Total), "N2", 80));
    private readonly NumericUpDown quantity = new() { Name = "quantity", Width = 98, Maximum = 9_999_999, Value = 1 };
    private readonly Label unit = ShopUi.Label("");
    private readonly Label found = ShopUi.Label("");
    private readonly Label total = ShopUi.Label("Итого 0,00 руб.", 16, true);
    private readonly Label purchaseStatus = ShopUi.Label("Учебный режим");
    private readonly ComboBox payment = new() { Name = "payment", Width = 128, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Button add = ShopUi.Button("В корзину", true);
    private readonly Button remove = ShopUi.Button("Убрать");
    private readonly Button clear = ShopUi.Button("Очистить");
    private readonly Button finish = ShopUi.Button("Оформить покупку", true);

    public StoreForm(StoreData data, string storeName)
    {
        this.data = data;
        Text = "Строй материалы и покупка в магазине";
        Size = new Size(1210, 705);
        MinimumSize = new Size(1020, 560);
        StartPosition = FormStartPosition.CenterScreen;
        ShopUi.Theme(this);
        var root = ShopUi.Layout(3);
        root.Padding = new Padding(14, 11, 14, 10);
        root.RowStyles[1] = new RowStyle(SizeType.Percent, 100);
        root.Controls.Add(Header(storeName), 0, 0);
        var columns = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill };
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 401));
        columns.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        columns.Controls.Add(CatalogPanel(), 0, 0);
        columns.Controls.Add(CartPanel(), 1, 0);
        root.Controls.Add(columns, 0, 1);
        purchaseStatus.Margin = new Padding(4, 7, 0, 1);
        root.Controls.Add(purchaseStatus, 0, 2);
        Controls.Add(root);

        catalog.SelectionChanged += (_, _) => SelectProduct();
        basket.SelectionChanged += (_, _) => UpdateButtons();
        add.Click += (_, _) => AddProduct();
        remove.Click += (_, _) =>
        {
            if (pendingRequest is not null || basket.CurrentRow?.DataBoundItem is not CartLine line) return;
            cart.Remove(line.ProductId);
            RefreshCart();
        };
        clear.Click += (_, _) =>
        {
            if (pendingRequest is not null) return;
            cart.Clear();
            RefreshCart();
        };
        finish.Click += (_, _) => Complete();
        payment.Items.AddRange(["Наличные", "Карта"]);
        payment.SelectedIndex = 0;
        UpdateButtons();
        Shown += (_, _) => Run(RefreshCatalog);
    }

    private TableLayoutPanel Header(string storeName)
    {
        var bar = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, Dock = DockStyle.Fill,
            Padding = new Padding(11, 8, 11, 8), BackColor = ShopUi.Tint, Margin = new Padding(0, 0, 0, 10) };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var title = ShopUi.Label(storeName, 19, true);
        title.ForeColor = ShopUi.Accent;
        bar.Controls.Add(title, 0, 0);
        var history = ShopUi.Button("История покупок");
        history.Click += (_, _) => Run(() =>
        {
            using var form = new HistoryForm(data);
            form.ShowDialog(this);
        });
        bar.Controls.Add(history, 1, 0);
        return bar;
    }

    private TableLayoutPanel CatalogPanel()
    {
        var panel = ShopUi.Layout(5);
        panel.Padding = new Padding(10);
        panel.BackColor = ShopUi.Paper;
        panel.Margin = new Padding(0, 0, 9, 0);
        panel.RowStyles[2] = new RowStyle(SizeType.Percent, 100);
        panel.Controls.Add(ShopUi.Label("Каталог", 14, true), 0, 0);
        var filter = ShopUi.ButtonRow(false);
        var find = ShopUi.Button("Найти");
        find.Click += (_, _) => Run(RefreshCatalog);
        search.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            Run(RefreshCatalog);
        };
        filter.Controls.AddRange([search, category, inStock, find]);
        panel.Controls.Add(filter, 0, 1);
        panel.Controls.Add(catalog, 0, 2);
        panel.Controls.Add(found, 0, 3);
        var actions = ShopUi.ButtonRow(false);
        var label = ShopUi.Label("Количество");
        label.Margin = new Padding(4, 10, 4, 0);
        quantity.Margin = new Padding(3, 5, 5, 0);
        unit.Margin = new Padding(2, 10, 12, 0);
        var update = ShopUi.Button("Обновить остатки");
        update.Click += (_, _) => Run(RefreshCatalog);
        actions.Controls.AddRange([label, quantity, unit, add, update]);
        panel.Controls.Add(actions, 0, 4);
        return panel;
    }

    private TableLayoutPanel CartPanel()
    {
        var panel = ShopUi.Layout(6);
        panel.BackColor = ShopUi.Paper;
        panel.Padding = new Padding(10);
        panel.Margin = new Padding(0);
        panel.RowStyles[1] = new RowStyle(SizeType.Percent, 100);
        panel.Controls.Add(ShopUi.Label("Корзина", 14, true), 0, 0);
        panel.Controls.Add(basket, 0, 1);
        var edits = ShopUi.ButtonRow(true);
        edits.Controls.AddRange([remove, clear]);
        panel.Controls.Add(edits, 0, 2);
        panel.Controls.Add(total, 0, 3);
        var method = ShopUi.ButtonRow(false);
        var label = ShopUi.Label("Способ оплаты");
        label.Margin = new Padding(3, 8, 9, 1);
        method.Controls.AddRange([label, payment]);
        panel.Controls.Add(method, 0, 4);
        var checkout = ShopUi.ButtonRow(true);
        checkout.Controls.Add(finish);
        panel.Controls.Add(checkout, 0, 5);
        return panel;
    }

    internal void RefreshCatalog()
    {
        if (category.Items.Count == 0)
        {
            var groups = data.Categories();
            groups.Insert(0, new Category(0, "Все категории"));
            category.DisplayMember = nameof(Category.Name);
            category.DataSource = groups;
        }
        var selected = (category.SelectedItem as Category)?.Id;
        var products = data.Catalog(search.Text, selected > 0 ? selected : null, inStock.Checked);
        catalog.DataSource = products;
        found.Text = products.Count == 0 ? "Товары не найдены." : $"Позиций в каталоге: {products.Count}";
        SelectProduct();
    }

    private void SelectProduct()
    {
        var product = catalog.CurrentRow?.DataBoundItem as Product;
        unit.Text = product?.Unit ?? "";
        quantity.DecimalPlaces = product?.AllowsFraction == true ? 3 : 0;
        quantity.Increment = product?.AllowsFraction == true ? 0.1m : 1m;
        quantity.Value = 1;
        UpdateButtons();
    }

    private void AddProduct()
    {
        if (pendingRequest is not null || catalog.CurrentRow?.DataBoundItem is not Product product) return;
        var value = quantity.Value;
        if (value <= 0 || (!product.AllowsFraction && value != decimal.Truncate(value))
            || value != decimal.Round(value, 3))
        {
            purchaseStatus.Text = product.AllowsFraction ? "Укажите положительное количество с точностью до 0,001."
                : "Укажите целое количество больше нуля.";
            return;
        }
        cart.TryGetValue(product.Id, out var saved);
        var count = value + (saved?.Quantity ?? 0);
        if (count > product.Stock)
        {
            purchaseStatus.Text = $"На складе {product.Stock:0.###} {product.Unit} Уже в корзине {saved?.Quantity ?? 0:0.###}.";
            return;
        }
        if (saved is not null && saved.UnitPrice != product.UnitPrice)
        {
            purchaseStatus.Text = "Цена изменилась. Удалите строку и добавьте товар снова.";
            return;
        }
        cart[product.Id] = new CartLine(product.Id, product.Name, product.Unit, product.UnitPrice, count);
        purchaseStatus.Text = $"Добавлено: {product.Name}.";
        RefreshCart();
    }

    private void RefreshCart()
    {
        basket.DataSource = cart.Values.ToList();
        total.Text = $"Итого {cart.Values.Sum(line => line.Total):N2} руб.";
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        var editable = pendingRequest is null;
        add.Enabled = editable && catalog.CurrentRow?.DataBoundItem is Product { Stock: > 0 };
        quantity.Enabled = add.Enabled;
        remove.Enabled = editable && basket.CurrentRow?.DataBoundItem is CartLine;
        clear.Enabled = editable && cart.Count > 0;
        payment.Enabled = editable;
        finish.Enabled = cart.Count > 0;
        finish.Text = editable ? "Оформить покупку" : "Повторить оформление";
    }

    private void Complete()
    {
        if (cart.Count == 0 || payment.SelectedItem is not string method) return;
        pendingRequest ??= Guid.NewGuid();
        UpdateButtons();
        int receipt;
        try { receipt = data.Complete(pendingRequest.Value, method, cart.Values); }
        catch (SqlException error) when (error.Number is >= 51011 and <= 51017)
        {
            if (error.Number == 51016)
            {
                purchaseStatus.Text = error.Message;
                return;
            }
            pendingRequest = null;
            if (error.Number is 51012 or 51014 or 51015) Run(RefreshCatalog);
            purchaseStatus.Text = error.Message;
            UpdateButtons();
            return;
        }
        catch (SqlException)
        {
            purchaseStatus.Text = "Ответ базы не получен. Нажмите «Повторить оформление».";
            return;
        }

        pendingRequest = null;
        cart.Clear();
        RefreshCart();
        purchaseStatus.Text = $"Покупка № {receipt:00000} сохранена.";
        try { RefreshCatalog(); }
        catch (SqlException) { purchaseStatus.Text += " Остатки можно обновить отдельной кнопкой."; }
    }

    private void Run(Action operation)
    {
        try { operation(); }
        catch (SqlException error) { purchaseStatus.Text = ShopUi.DataError(error); }
    }
}

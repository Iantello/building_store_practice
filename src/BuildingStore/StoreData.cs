using System.Data;
using Microsoft.Data.SqlClient;

namespace BuildingStore;

internal sealed record Category(int Id, string Name);
internal sealed record Product(int Id, string Article, string Name, string Category, string Unit,
    bool AllowsFraction, decimal UnitPrice, decimal Stock);
internal sealed record CartLine(int ProductId, string Name, string Unit, decimal UnitPrice, decimal Quantity)
{
    public decimal Total => decimal.Round(UnitPrice * Quantity, 2, MidpointRounding.AwayFromZero);
}
internal sealed record Receipt(int Id, DateTime SoldAt, string PaidWith, int Lines, decimal Total);
internal sealed record ReceiptLine(string Article, string Name, string Unit, decimal Quantity, decimal UnitPrice, decimal Total);

internal sealed class StoreData(string connectionString)
{
    private static SqlParameter Number(string key, int? value) =>
        new(key, SqlDbType.Int) { Value = (object?)value ?? DBNull.Value };

    private SqlConnection Connect()
    {
        var connection = new SqlConnection(connectionString);
        try { connection.Open(); return connection; }
        catch { connection.Dispose(); throw; }
    }

    private List<T> Query<T>(string sql, Func<SqlDataReader, T> convert, params SqlParameter[] parameters)
    {
        using var connection = Connect();
        using var command = new SqlCommand(sql, connection);
        command.Parameters.AddRange(parameters);
        using var reader = command.ExecuteReader();
        var result = new List<T>();
        while (reader.Read()) result.Add(convert(reader));
        return result;
    }

    public List<Category> Categories() => Query("SELECT CategoryId,Name FROM dbo.Categories ORDER BY CategoryId;",
        row => new Category(row.GetInt32(0), row.GetString(1)));

    public List<Product> Catalog(string term, int? category, bool inStock) => Query("""
        SELECT p.ProductId,p.Sku,p.Name,c.Name,u.Name,u.AllowsFraction,p.UnitPrice,p.Stock
        FROM dbo.Products p JOIN dbo.Categories c ON c.CategoryId=p.CategoryId
        JOIN dbo.Units u ON u.UnitId=p.UnitId
        WHERE (@category IS NULL OR p.CategoryId=@category) AND (@stock=0 OR p.Stock>0)
          AND (@term=N'' OR CHARINDEX(@term,p.Name COLLATE Cyrillic_General_100_CI_AS)>0
                        OR CHARINDEX(@term,p.Sku COLLATE Cyrillic_General_100_CI_AS)>0)
        ORDER BY p.CategoryId,p.Sku;
        """, r => new Product(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3),
            r.GetString(4), r.GetBoolean(5), r.GetDecimal(6), r.GetDecimal(7)),
        new SqlParameter("@term", SqlDbType.NVarChar, 100) { Value = term.Trim() },
        Number("@category", category), new SqlParameter("@stock", SqlDbType.Bit) { Value = inStock });

    public int Complete(Guid requestId, string payment, IReadOnlyCollection<CartLine> lines)
    {
        using var selection = new DataTable();
        selection.Columns.Add("ProductId", typeof(int));
        selection.Columns.Add("Quantity", typeof(decimal));
        selection.Columns.Add("UnitPrice", typeof(decimal));
        foreach (var line in lines) selection.Rows.Add(line.ProductId, line.Quantity, line.UnitPrice);
        using var connection = Connect();
        using var command = new SqlCommand("dbo.CompleteSale", connection) { CommandType = CommandType.StoredProcedure };
        command.Parameters.Add("@RequestId", SqlDbType.UniqueIdentifier).Value = requestId;
        command.Parameters.Add("@PaidWith", SqlDbType.NVarChar, 12).Value = payment;
        command.Parameters.Add(new SqlParameter("@Lines", SqlDbType.Structured)
            { TypeName = "dbo.PurchaseLines", Value = selection });
        return (int)command.ExecuteScalar()!;
    }

    public List<Receipt> Receipts(int? number) => Query("""
        SELECT TOP (200) s.SaleId,s.SoldAt,s.PaidWith,COUNT(l.ProductId),SUM(l.LineTotal)
        FROM dbo.Sales s JOIN dbo.SaleItems l ON l.SaleId=s.SaleId
        WHERE @number IS NULL OR s.SaleId=@number
        GROUP BY s.SaleId,s.SoldAt,s.PaidWith ORDER BY s.SaleId DESC;
        """, r => new Receipt(r.GetInt32(0),r.GetDateTime(1),r.GetString(2),r.GetInt32(3),r.GetDecimal(4)),
        Number("@number",number));

    public List<ReceiptLine> ReceiptLines(int number) => Query("""
        SELECT p.Sku,p.Name,u.Name,l.Quantity,l.UnitPrice,l.LineTotal
        FROM dbo.SaleItems l JOIN dbo.Products p ON p.ProductId=l.ProductId
        JOIN dbo.Units u ON u.UnitId=p.UnitId WHERE l.SaleId=@number ORDER BY p.Sku;
        """, r => new ReceiptLine(r.GetString(0),r.GetString(1),r.GetString(2),r.GetDecimal(3),r.GetDecimal(4),r.GetDecimal(5)),
        Number("@number",number));
}

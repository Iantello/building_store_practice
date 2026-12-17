-- Учебный универсальный строительный магазин. Запускать один раз на чистой базе.
IF DB_ID(N'BuildingStorePractice') IS NULL
    EXEC (N'CREATE DATABASE BuildingStorePractice');
GO
USE BuildingStorePractice;
GO
SET XACT_ABORT ON;
BEGIN TRANSACTION;

CREATE TABLE dbo.Categories (
    CategoryId int IDENTITY CONSTRAINT PK_Categories PRIMARY KEY,
    Name nvarchar(40) NOT NULL CONSTRAINT UQ_Categories_Name UNIQUE
);
CREATE TABLE dbo.Units (
    UnitId int IDENTITY CONSTRAINT PK_Units PRIMARY KEY,
    Name nvarchar(10) NOT NULL CONSTRAINT UQ_Units_Name UNIQUE,
    AllowsFraction bit NOT NULL
);
CREATE TABLE dbo.Products (
    ProductId int IDENTITY CONSTRAINT PK_Products PRIMARY KEY,
    CategoryId int NOT NULL CONSTRAINT FK_Products_Categories REFERENCES dbo.Categories(CategoryId),
    UnitId int NOT NULL CONSTRAINT FK_Products_Units REFERENCES dbo.Units(UnitId),
    Sku varchar(16) NOT NULL CONSTRAINT UQ_Products_Sku UNIQUE,
    Name nvarchar(100) NOT NULL,
    UnitPrice decimal(10,2) NOT NULL CONSTRAINT CK_Products_Price CHECK (UnitPrice > 0),
    Stock decimal(10,3) NOT NULL CONSTRAINT CK_Products_Stock CHECK (Stock >= 0)
);
CREATE TABLE dbo.Sales (
    SaleId int IDENTITY CONSTRAINT PK_Sales PRIMARY KEY,
    RequestId uniqueidentifier NOT NULL CONSTRAINT UQ_Sales_Request UNIQUE,
    SoldAt datetime2(0) NOT NULL CONSTRAINT DF_Sales_SoldAt DEFAULT SYSDATETIME(),
    PaidWith nvarchar(12) NOT NULL CONSTRAINT CK_Sales_PaidWith CHECK (PaidWith IN (N'Наличные',N'Карта'))
);
CREATE TABLE dbo.SaleItems (
    SaleId int NOT NULL CONSTRAINT FK_SaleItems_Sales REFERENCES dbo.Sales(SaleId),
    ProductId int NOT NULL CONSTRAINT FK_SaleItems_Products REFERENCES dbo.Products(ProductId),
    Quantity decimal(10,3) NOT NULL CONSTRAINT CK_SaleItems_Quantity CHECK (Quantity > 0),
    UnitPrice decimal(10,2) NOT NULL CONSTRAINT CK_SaleItems_Price CHECK (UnitPrice > 0),
    LineTotal AS CAST(ROUND(Quantity * UnitPrice, 2) AS decimal(17,2)) PERSISTED,
    CONSTRAINT PK_SaleItems PRIMARY KEY (SaleId,ProductId)
);

INSERT dbo.Categories(Name)
VALUES (N'Стройматериалы'),(N'Расходники'),(N'Инструменты'),(N'Хозяйственные товары');
INSERT dbo.Units(Name,AllowsFraction)
VALUES (N'шт.',0),(N'меш.',0),(N'уп.',0),(N'кг',1),(N'м',1),(N'рул.',0),(N'л',1);

INSERT dbo.Products(CategoryId,UnitId,Sku,Name,UnitPrice,Stock) VALUES
 (1,2,'MAT-001',N'Цемент М500, 25 кг',495.00,48),
 (1,2,'MAT-002',N'Штукатурка гипсовая, 30 кг',620.00,32),
 (1,1,'MAT-003',N'Гипсокартон 12,5 мм',589.00,24),
 (1,4,'MAT-004',N'Песок строительный',18.50,260.000),
 (1,5,'MAT-005',N'Брус строганый 40 × 50 мм',115.00,42.500),
 (1,2,'MAT-006',N'Клей плиточный, 25 кг',545.00,36),
 (2,3,'CON-001',N'Саморезы по дереву, 100 шт.',165.00,56),
 (2,6,'CON-002',N'Лента малярная 48 мм',109.00,40),
 (2,1,'CON-003',N'Диск отрезной 125 мм',88.00,64),
 (2,3,'CON-004',N'Дюбели 6 × 40, 50 шт.',119.00,0),
 (2,1,'CON-005',N'Сверло по металлу 6 мм',139.00,21),
 (2,6,'CON-006',N'Изолента ПВХ, 20 м',79.00,75),
 (3,1,'TOOL-001',N'Рулетка 5 м',329.00,18),
 (3,1,'TOOL-002',N'Молоток 500 г',469.00,12),
 (3,1,'TOOL-003',N'Шуруповёрт 12 В',3490.00,7),
 (3,1,'TOOL-004',N'Уровень строительный 60 см',649.00,15),
 (3,1,'TOOL-005',N'Шпатель 100 мм',139.00,30),
 (3,3,'TOOL-006',N'Набор отвёрток, 6 предметов',790.00,9),
 (4,1,'HOME-001',N'Ведро пластиковое 10 л',259.00,25),
 (4,3,'HOME-002',N'Мешки для мусора 120 л',149.00,33),
 (4,1,'HOME-003',N'Щётка хозяйственная',179.00,14),
 (4,3,'HOME-004',N'Перчатки хозяйственные',129.00,28),
 (4,7,'HOME-005',N'Средство для мытья пола',175.00,24.750),
 (4,1,'HOME-006',N'Контейнер для хранения 5 л',299.00,19);
COMMIT TRANSACTION;
GO

CREATE TYPE dbo.PurchaseLines AS TABLE (
    ProductId int PRIMARY KEY,
    Quantity decimal(10,3) NOT NULL,
    UnitPrice decimal(10,2) NOT NULL
);
GO

CREATE PROCEDURE dbo.CompleteSale
    @RequestId uniqueidentifier, @PaidWith nvarchar(12), @Lines dbo.PurchaseLines READONLY
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @RequestId IS NULL OR @PaidWith IS NULL OR @PaidWith NOT IN (N'Наличные',N'Карта')
       OR NOT EXISTS (SELECT 1 FROM @Lines) OR EXISTS (SELECT 1 FROM @Lines WHERE Quantity <= 0)
        THROW 51011, N'Укажите способ оплаты и добавьте товары с положительным количеством.', 1;

    BEGIN TRANSACTION;
    DECLARE @Lock int, @SaleId int, @SavedMethod nvarchar(12);
    EXEC @Lock = sys.sp_getapplock @Resource=N'BuildingStore.Sales', @LockMode=N'Exclusive',
        @LockOwner=N'Transaction', @LockTimeout=5000;
    IF @Lock < 0 THROW 51016, N'Сейчас сохраняется другая покупка. Повторите оформление.', 1;

    SELECT @SaleId=SaleId,@SavedMethod=PaidWith FROM dbo.Sales WHERE RequestId=@RequestId;
    IF @SaleId IS NOT NULL
    BEGIN
        IF @SavedMethod <> @PaidWith OR EXISTS (
            SELECT ProductId,Quantity,UnitPrice FROM @Lines
            EXCEPT SELECT ProductId,Quantity,UnitPrice FROM dbo.SaleItems WHERE SaleId=@SaleId
        ) OR EXISTS (
            SELECT ProductId,Quantity,UnitPrice FROM dbo.SaleItems WHERE SaleId=@SaleId
            EXCEPT SELECT ProductId,Quantity,UnitPrice FROM @Lines
        )
            THROW 51017, N'Номер операции уже использован для другой покупки.', 1;
        COMMIT TRANSACTION;
        SELECT @SaleId;
        RETURN;
    END;

    IF EXISTS (SELECT ProductId FROM @Lines EXCEPT SELECT ProductId FROM dbo.Products)
        THROW 51012, N'Одна из позиций отсутствует в каталоге.', 1;
    IF EXISTS (
        SELECT 1 FROM @Lines l JOIN dbo.Products p ON p.ProductId=l.ProductId
        JOIN dbo.Units u ON u.UnitId=p.UnitId
        WHERE u.AllowsFraction=0 AND l.Quantity<>FLOOR(l.Quantity))
        THROW 51013, N'Штучное количество должно быть целым.', 1;
    IF EXISTS (
        SELECT 1 FROM @Lines l JOIN dbo.Products p WITH (UPDLOCK,HOLDLOCK) ON p.ProductId=l.ProductId
        WHERE l.UnitPrice<>p.UnitPrice)
        THROW 51014, N'Цена изменилась. Удалите строку и добавьте товар снова.', 1;
    IF EXISTS (
        SELECT 1 FROM @Lines l JOIN dbo.Products p WITH (UPDLOCK,HOLDLOCK) ON p.ProductId=l.ProductId
        WHERE l.Quantity>p.Stock)
        THROW 51015, N'Остатка одного из товаров недостаточно.', 1;

    INSERT dbo.Sales(RequestId,PaidWith) VALUES (@RequestId,@PaidWith);
    SET @SaleId=CONVERT(int,SCOPE_IDENTITY());
    INSERT dbo.SaleItems(SaleId,ProductId,Quantity,UnitPrice)
        SELECT @SaleId,l.ProductId,l.Quantity,p.UnitPrice FROM @Lines l JOIN dbo.Products p ON p.ProductId=l.ProductId;
    UPDATE p SET Stock=p.Stock-l.Quantity FROM dbo.Products p JOIN @Lines l ON l.ProductId=p.ProductId;
    COMMIT TRANSACTION;
    SELECT @SaleId;
END;
GO

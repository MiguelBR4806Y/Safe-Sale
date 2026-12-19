using System;
using System.Collections.Generic;
using MySqlConnector;
using SS.Services;

namespace SS.Data;

public static class DatabaseInitializer
{
    public static void Initialize(string appConnectionString, string? serverAdminConnectionString = null)
    {
        using var conn = new MySqlConnection(appConnectionString);
        conn.Open();

        CreateSchema(conn);
        MigrateExistingSchema(conn);
        MigrateCategories(conn);
        MigrateSalesCashSession(conn);
        MigrateSalesIva(conn);
        SeedDefaultAdmin(conn);
        SeedCategories(conn);
        SeedDefaultProducts(conn);
        SeedSettings(conn);

        // Triggers y procedimientos requieren privilegios elevados cuando el
        // servidor tiene binlog activo; se crean con la conexión administrativa.
        using var adminConn = new MySqlConnection(serverAdminConnectionString ?? appConnectionString);
        adminConn.Open();
        CreateProgrammabilityObjects(adminConn);
    }

    private static void Execute(MySqlConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static bool ColumnExists(MySqlConnection conn, string table, string column)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT COUNT(*)
            FROM INFORMATION_SCHEMA.COLUMNS
            WHERE TABLE_SCHEMA = DATABASE()
              AND TABLE_NAME = @table
              AND COLUMN_NAME = @column";
        cmd.Parameters.AddWithValue("@table", table);
        cmd.Parameters.AddWithValue("@column", column);
        return Convert.ToInt64(cmd.ExecuteScalar()) > 0;
    }

    private static void EnsureColumn(MySqlConnection conn, string table, string column, string definition)
    {
        if (!ColumnExists(conn, table, column))
            Execute(conn, $"ALTER TABLE `{table}` ADD COLUMN `{column}` {definition}");
    }

    private static void EnsureIndex(MySqlConnection conn, string table, string indexName, string columns, bool unique = false)
    {
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = @"
                SELECT COUNT(*)
                FROM INFORMATION_SCHEMA.STATISTICS
                WHERE TABLE_SCHEMA = DATABASE()
                  AND TABLE_NAME = @table
                  AND INDEX_NAME = @index";
            cmd.Parameters.AddWithValue("@table", table);
            cmd.Parameters.AddWithValue("@index", indexName);
            if (Convert.ToInt64(cmd.ExecuteScalar()) > 0)
                return;
        }

        var kind = unique ? "UNIQUE" : "";
        Execute(conn, $"CREATE {kind} INDEX `{indexName}` ON `{table}` ({columns})");
    }

    private static void EnsureForeignKey(MySqlConnection conn, string table, string constraintName, string column, string referencedTable)
    {
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = @"
                SELECT COUNT(*)
                FROM INFORMATION_SCHEMA.TABLE_CONSTRAINTS
                WHERE CONSTRAINT_SCHEMA = DATABASE()
                  AND TABLE_NAME = @table
                  AND CONSTRAINT_NAME = @constraint";
            cmd.Parameters.AddWithValue("@table", table);
            cmd.Parameters.AddWithValue("@constraint", constraintName);
            if (Convert.ToInt64(cmd.ExecuteScalar()) > 0)
                return;
        }

        Execute(conn, $@"ALTER TABLE `{table}` ADD CONSTRAINT `{constraintName}`
            FOREIGN KEY (`{column}`) REFERENCES `{referencedTable}`(id)");
    }

    private static void CreateSchema(MySqlConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            CREATE TABLE IF NOT EXISTS categories (
                id INT AUTO_INCREMENT PRIMARY KEY,
                name VARCHAR(120) NOT NULL UNIQUE,
                icon VARCHAR(32) DEFAULT '',
                color VARCHAR(16) DEFAULT '#2563EB'
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

            CREATE TABLE IF NOT EXISTS suppliers (
                id INT AUTO_INCREMENT PRIMARY KEY,
                name VARCHAR(160) NOT NULL,
                contact VARCHAR(120) DEFAULT '',
                email VARCHAR(160) DEFAULT '',
                phone VARCHAR(40) DEFAULT '',
                active TINYINT(1) NOT NULL DEFAULT 1,
                created_at DATETIME DEFAULT CURRENT_TIMESTAMP
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

            CREATE TABLE IF NOT EXISTS products (
                id INT AUTO_INCREMENT PRIMARY KEY,
                name VARCHAR(255) NOT NULL,
                description VARCHAR(500) DEFAULT '',
                barcode VARCHAR(64) NULL UNIQUE,
                price DECIMAL(12,2) NOT NULL,
                cost DECIMAL(12,2) NOT NULL DEFAULT 0,
                stock INT DEFAULT 0,
                category_id INT NULL,
                supplier_id INT NULL,
                min_stock INT DEFAULT 5,
                created_at DATETIME DEFAULT CURRENT_TIMESTAMP,
                CONSTRAINT fk_products_category FOREIGN KEY (category_id) REFERENCES categories(id)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

            CREATE TABLE IF NOT EXISTS users (
                id INT AUTO_INCREMENT PRIMARY KEY,
                username VARCHAR(64) NOT NULL UNIQUE,
                password_hash VARCHAR(255) NOT NULL,
                role VARCHAR(16) NOT NULL,
                modules VARCHAR(64) NOT NULL DEFAULT 'ventas',
                commission_pct DECIMAL(5,2) NOT NULL DEFAULT 0,
                created_at DATETIME DEFAULT CURRENT_TIMESTAMP,
                CONSTRAINT chk_users_role CHECK (role IN ('admin','cashier'))
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

            CREATE TABLE IF NOT EXISTS clients (
                id INT AUTO_INCREMENT PRIMARY KEY,
                code VARCHAR(16) NOT NULL UNIQUE,
                name VARCHAR(160) NOT NULL,
                phone VARCHAR(40) DEFAULT '',
                email VARCHAR(160) DEFAULT '',
                credit_limit DECIMAL(12,2) NOT NULL DEFAULT 0,
                credit_used DECIMAL(12,2) NOT NULL DEFAULT 0,
                created_at DATETIME DEFAULT CURRENT_TIMESTAMP
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

            CREATE TABLE IF NOT EXISTS promotions (
                id INT AUTO_INCREMENT PRIMARY KEY,
                name VARCHAR(160) NOT NULL,
                kind VARCHAR(16) NOT NULL DEFAULT 'porcentaje',
                value DECIMAL(12,2) NOT NULL DEFAULT 0,
                product_id INT NULL,
                category_id INT NULL,
                active TINYINT(1) NOT NULL DEFAULT 1,
                start_date DATE NULL,
                end_date DATE NULL,
                created_at DATETIME DEFAULT CURRENT_TIMESTAMP
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

            CREATE TABLE IF NOT EXISTS cash_sessions (
                id INT AUTO_INCREMENT PRIMARY KEY,
                user_id INT NOT NULL,
                opened_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
                closed_at DATETIME NULL,
                opening_amount DECIMAL(12,2) NOT NULL DEFAULT 0,
                closing_amount DECIMAL(12,2) NULL,
                cash_sales DECIMAL(12,2) NOT NULL DEFAULT 0,
                total_sales DECIMAL(12,2) NOT NULL DEFAULT 0,
                expected_cash DECIMAL(12,2) NOT NULL DEFAULT 0,
                difference DECIMAL(12,2) NULL,
                CONSTRAINT fk_cash_sessions_user FOREIGN KEY (user_id) REFERENCES users(id),
                INDEX idx_cash_user_open (user_id, closed_at)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

            CREATE TABLE IF NOT EXISTS sales (
                id INT AUTO_INCREMENT PRIMARY KEY,
                user_id INT NULL,
                cash_session_id INT NULL,
                client_id INT NULL,
                subtotal DECIMAL(12,2) NOT NULL DEFAULT 0,
                discount DECIMAL(12,2) NOT NULL DEFAULT 0,
                iva_rate DECIMAL(5,2) NOT NULL DEFAULT 0,
                iva_amount DECIMAL(12,2) NOT NULL DEFAULT 0,
                total DECIMAL(12,2) NOT NULL,
                total_cost DECIMAL(12,2) NOT NULL DEFAULT 0,
                payment_method VARCHAR(32) DEFAULT '',
                estado VARCHAR(16) NOT NULL DEFAULT 'completada',
                cash_received DECIMAL(12,2) NULL,
                change_amount DECIMAL(12,2) NULL,
                anulada_en DATETIME NULL,
                anulada_por INT NULL,
                motivo_anulacion VARCHAR(255) DEFAULT '',
                idempotency_key VARCHAR(80) NULL,
                created_at DATETIME DEFAULT CURRENT_TIMESTAMP,
                CONSTRAINT fk_sales_user FOREIGN KEY (user_id) REFERENCES users(id),
                CONSTRAINT fk_sales_cash_session FOREIGN KEY (cash_session_id) REFERENCES cash_sessions(id)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

            CREATE TABLE IF NOT EXISTS sale_items (
                id INT AUTO_INCREMENT PRIMARY KEY,
                sale_id INT NOT NULL,
                product_id INT NOT NULL,
                quantity INT NOT NULL,
                price_sold DECIMAL(12,2) NOT NULL,
                cost_unit DECIMAL(12,2) NOT NULL DEFAULT 0,
                discount_share DECIMAL(12,2) NOT NULL DEFAULT 0,
                CONSTRAINT fk_sale_items_sale FOREIGN KEY (sale_id) REFERENCES sales(id),
                CONSTRAINT fk_sale_items_product FOREIGN KEY (product_id) REFERENCES products(id)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

            CREATE TABLE IF NOT EXISTS product_audit (
                id INT AUTO_INCREMENT PRIMARY KEY,
                product_id INT NOT NULL,
                action VARCHAR(10) NOT NULL,
                old_price DECIMAL(12,2) NULL,
                new_price DECIMAL(12,2) NULL,
                old_stock INT NULL,
                new_stock INT NULL,
                changed_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
                INDEX idx_audit_product (product_id),
                INDEX idx_audit_changed (changed_at)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

            CREATE TABLE IF NOT EXISTS purchases (
                id INT AUTO_INCREMENT PRIMARY KEY,
                supplier_id INT NULL,
                user_id INT NULL,
                total DECIMAL(12,2) NOT NULL DEFAULT 0,
                status VARCHAR(16) NOT NULL DEFAULT 'completada',
                created_at DATETIME DEFAULT CURRENT_TIMESTAMP,
                annulled_at DATETIME NULL
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

            CREATE TABLE IF NOT EXISTS purchase_items (
                id INT AUTO_INCREMENT PRIMARY KEY,
                purchase_id INT NOT NULL,
                product_id INT NOT NULL,
                quantity INT NOT NULL,
                unit_cost DECIMAL(12,2) NOT NULL,
                CONSTRAINT fk_purchase_items_purchase FOREIGN KEY (purchase_id) REFERENCES purchases(id),
                CONSTRAINT fk_purchase_items_product FOREIGN KEY (product_id) REFERENCES products(id)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

            CREATE TABLE IF NOT EXISTS expenses (
                id INT AUTO_INCREMENT PRIMARY KEY,
                category VARCHAR(80) NOT NULL DEFAULT 'general',
                description VARCHAR(255) DEFAULT '',
                amount DECIMAL(12,2) NOT NULL DEFAULT 0,
                expense_date DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
                purchase_id INT NULL,
                created_at DATETIME DEFAULT CURRENT_TIMESTAMP
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

            CREATE TABLE IF NOT EXISTS stock_movements (
                id INT AUTO_INCREMENT PRIMARY KEY,
                product_id INT NOT NULL,
                kind VARCHAR(24) NOT NULL,
                quantity INT NOT NULL,
                reference VARCHAR(80) DEFAULT '',
                created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
                INDEX idx_movement_product (product_id, created_at)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

            CREATE TABLE IF NOT EXISTS employees (
                id INT AUTO_INCREMENT PRIMARY KEY,
                name VARCHAR(160) NOT NULL,
                position VARCHAR(120) DEFAULT '',
                salary DECIMAL(12,2) NOT NULL DEFAULT 0,
                active TINYINT(1) NOT NULL DEFAULT 1,
                hire_date DATE NULL,
                user_id INT NULL,
                commission_pct DECIMAL(5,2) NOT NULL DEFAULT 0,
                created_at DATETIME DEFAULT CURRENT_TIMESTAMP
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

            CREATE TABLE IF NOT EXISTS bonuses (
                id INT AUTO_INCREMENT PRIMARY KEY,
                employee_id INT NOT NULL,
                concept VARCHAR(160) NOT NULL,
                amount DECIMAL(12,2) NOT NULL DEFAULT 0,
                bonus_date DATE NOT NULL,
                recurring TINYINT(1) NOT NULL DEFAULT 0,
                created_at DATETIME DEFAULT CURRENT_TIMESTAMP,
                CONSTRAINT fk_bonuses_employee FOREIGN KEY (employee_id) REFERENCES employees(id) ON DELETE CASCADE
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

            CREATE TABLE IF NOT EXISTS vacations (
                id INT AUTO_INCREMENT PRIMARY KEY,
                employee_id INT NOT NULL,
                days DECIMAL(5,1) NOT NULL,
                taken_date DATE NOT NULL,
                note VARCHAR(200) DEFAULT '',
                created_at DATETIME DEFAULT CURRENT_TIMESTAMP,
                CONSTRAINT fk_vacations_employee FOREIGN KEY (employee_id) REFERENCES employees(id) ON DELETE CASCADE
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

            CREATE TABLE IF NOT EXISTS events (
                id INT AUTO_INCREMENT PRIMARY KEY,
                user_id INT NULL,
                kind VARCHAR(64) NOT NULL,
                entity VARCHAR(64) DEFAULT '',
                entity_id INT NULL,
                detail VARCHAR(800) DEFAULT '',
                created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
                INDEX idx_events_created (created_at),
                INDEX idx_events_kind (kind)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

            CREATE TABLE IF NOT EXISTS settings (
                setting_key VARCHAR(64) PRIMARY KEY,
                setting_value TEXT NULL
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;";

        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Migraciones idempotentes sobre bases creadas por versiones anteriores.
    /// </summary>
    private static void MigrateExistingSchema(MySqlConnection conn)
    {
        var hadProductCost = ColumnExists(conn, "products", "cost");
        var hadSalesTotalCost = ColumnExists(conn, "sales", "total_cost");

        EnsureColumn(conn, "products", "description", "VARCHAR(500) DEFAULT ''");
        EnsureColumn(conn, "products", "cost", "DECIMAL(12,2) NOT NULL DEFAULT 0");
        EnsureColumn(conn, "products", "supplier_id", "INT NULL");
        EnsureColumn(conn, "products", "created_at", "DATETIME DEFAULT CURRENT_TIMESTAMP");

        EnsureColumn(conn, "users", "modules", "VARCHAR(64) NOT NULL DEFAULT 'ventas'");
        EnsureColumn(conn, "users", "commission_pct", "DECIMAL(5,2) NOT NULL DEFAULT 0");
        Execute(conn, "UPDATE users SET modules = 'ventas,contabilidad,rrhh' WHERE role = 'admin'");

        EnsureColumn(conn, "sales", "client_id", "INT NULL");
        EnsureColumn(conn, "sales", "discount", "DECIMAL(12,2) NOT NULL DEFAULT 0");
        EnsureColumn(conn, "sales", "total_cost", "DECIMAL(12,2) NOT NULL DEFAULT 0");
        EnsureColumn(conn, "sales", "estado", "VARCHAR(16) NOT NULL DEFAULT 'completada'");
        EnsureColumn(conn, "sales", "cash_received", "DECIMAL(12,2) NULL");
        EnsureColumn(conn, "sales", "change_amount", "DECIMAL(12,2) NULL");
        EnsureColumn(conn, "sales", "anulada_en", "DATETIME NULL");
        EnsureColumn(conn, "sales", "anulada_por", "INT NULL");
        EnsureColumn(conn, "sales", "motivo_anulacion", "VARCHAR(255) DEFAULT ''");
        EnsureColumn(conn, "sales", "idempotency_key", "VARCHAR(80) NULL");

        EnsureColumn(conn, "sale_items", "cost_unit", "DECIMAL(12,2) NOT NULL DEFAULT 0");
        EnsureColumn(conn, "sale_items", "discount_share", "DECIMAL(12,2) NOT NULL DEFAULT 0");

        EnsureIndex(conn, "sales", "idx_sales_created", "created_at");
        EnsureIndex(conn, "sales", "idx_sales_estado", "estado");
        EnsureIndex(conn, "sales", "uq_sales_idempotency", "user_id, idempotency_key", unique: true);
        EnsureIndex(conn, "sale_items", "idx_sale_items_sale", "sale_id");
        EnsureIndex(conn, "products", "idx_products_supplier", "supplier_id");
        EnsureIndex(conn, "expenses", "idx_expenses_date", "expense_date");
        EnsureIndex(conn, "purchases", "idx_purchases_created", "created_at");
        EnsureIndex(conn, "clients", "idx_clients_code", "code");

        EnsureForeignKey(conn, "products", "fk_products_supplier", "supplier_id", "suppliers");

        if (!hadProductCost)
        {
            // La columna de costo se acaba de crear: se estima para el inventario de demostración.
            Execute(conn, "UPDATE products SET cost = ROUND(price * 0.7, 2) WHERE cost = 0");
        }

        if (!hadSalesTotalCost)
        {
            // Ventas históricas sin costo congelado: se usa el costo actual como aproximación.
            Execute(conn, @"
                UPDATE sales s
                SET s.total_cost = (
                    SELECT COALESCE(SUM(si.quantity * COALESCE(NULLIF(si.cost_unit, 0), p.cost, 0)), 0)
                    FROM sale_items si
                    LEFT JOIN products p ON p.id = si.product_id
                    WHERE si.sale_id = s.id
                )
                WHERE s.total_cost = 0");
        }
    }

    private static void MigrateCategories(MySqlConnection conn)
    {
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        using (var infoCmd = conn.CreateCommand())
        {
            infoCmd.CommandText = @"
                SELECT COLUMN_NAME
                FROM INFORMATION_SCHEMA.COLUMNS
                WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'categories'";

            using var reader = infoCmd.ExecuteReader();
            while (reader.Read())
                columns.Add(reader.GetString(0));
        }

        if (!columns.Contains("icon"))
            Execute(conn, "ALTER TABLE categories ADD COLUMN icon VARCHAR(32) DEFAULT ''");

        if (!columns.Contains("color"))
            Execute(conn, "ALTER TABLE categories ADD COLUMN color VARCHAR(16) DEFAULT '#2563EB'");

        // La interfaz sobria ya no usa emojis ni el violeta anterior.
        Execute(conn, "UPDATE categories SET icon = '' WHERE icon <> ''");
        Execute(conn, @"
            UPDATE categories SET color = CASE color
                WHEN '#8D6E63' THEN '#475569'
                WHEN '#42A5F5' THEN '#0EA5E9'
                WHEN '#FFB74D' THEN '#D97706'
                WHEN '#EF5350' THEN '#DC2626'
                WHEN '#66BB6A' THEN '#16A34A'
                WHEN '#AB47BC' THEN '#2563EB'
                WHEN '#FF7043' THEN '#EA580C'
                WHEN '#26C6DA' THEN '#0891B2'
                WHEN '#78909C' THEN '#64748B'
                WHEN '#7B1FA2' THEN '#2563EB'
                ELSE color
            END
            WHERE color LIKE '#%'");
    }

    private static void MigrateSalesCashSession(MySqlConnection conn)
    {
        var hasColumn = ColumnExists(conn, "sales", "cash_session_id");

        if (!hasColumn)
            Execute(conn, "ALTER TABLE sales ADD COLUMN cash_session_id INT NULL");

        var hasConstraint = false;

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = @"
                SELECT COUNT(*)
                FROM INFORMATION_SCHEMA.TABLE_CONSTRAINTS
                WHERE CONSTRAINT_SCHEMA = DATABASE()
                  AND TABLE_NAME = 'sales'
                  AND CONSTRAINT_NAME = 'fk_sales_cash_session'";
            hasConstraint = Convert.ToInt64(cmd.ExecuteScalar()) > 0;
        }

        if (!hasConstraint)
        {
            Execute(conn, @"
                ALTER TABLE sales
                ADD CONSTRAINT fk_sales_cash_session
                FOREIGN KEY (cash_session_id) REFERENCES cash_sessions(id)");
        }
    }

    private static void MigrateSalesIva(MySqlConnection conn)
    {
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = @"
                SELECT COLUMN_NAME
                FROM INFORMATION_SCHEMA.COLUMNS
                WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'sales'";

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                columns.Add(reader.GetString(0));
        }

        if (!columns.Contains("subtotal"))
            Execute(conn, "ALTER TABLE sales ADD COLUMN subtotal DECIMAL(12,2) NOT NULL DEFAULT 0");

        if (!columns.Contains("iva_rate"))
            Execute(conn, "ALTER TABLE sales ADD COLUMN iva_rate DECIMAL(5,2) NOT NULL DEFAULT 0");

        if (!columns.Contains("iva_amount"))
            Execute(conn, "ALTER TABLE sales ADD COLUMN iva_amount DECIMAL(12,2) NOT NULL DEFAULT 0");

        // Ventas anteriores: el total guardado ya era el total cobrado, sin IVA discriminado.
        Execute(conn, "UPDATE sales SET subtotal = total WHERE subtotal = 0 AND iva_amount = 0");
    }

    /// <summary>
    /// Objetos de base de datos: vista de stock bajo, triggers de auditoría y
    /// procedimiento de cobro transaccional (ACID con ROLLBACK).
    /// </summary>
    private static void CreateProgrammabilityObjects(MySqlConnection conn)
    {
        Execute(conn, @"
            CREATE OR REPLACE VIEW vw_stock_bajo AS
            SELECT p.id, p.name, p.barcode, p.price, p.stock, p.min_stock,
                   p.category_id, c.name AS category_name
            FROM products p
            LEFT JOIN categories c ON c.id = p.category_id
            WHERE p.stock <= p.min_stock");

        Execute(conn, "DROP TRIGGER IF EXISTS trg_products_audit_insert");
        Execute(conn, @"
            CREATE TRIGGER trg_products_audit_insert
            AFTER INSERT ON products
            FOR EACH ROW
            INSERT INTO product_audit
                (product_id, action, old_price, new_price, old_stock, new_stock, changed_at)
            VALUES
                (NEW.id, 'INSERT', NULL, NEW.price, NULL, NEW.stock, NOW())");

        Execute(conn, "DROP TRIGGER IF EXISTS trg_products_audit_update");
        Execute(conn, @"
            CREATE TRIGGER trg_products_audit_update
            AFTER UPDATE ON products
            FOR EACH ROW
            BEGIN
                IF OLD.price <> NEW.price OR OLD.stock <> NEW.stock OR OLD.cost <> NEW.cost THEN
                    INSERT INTO product_audit
                        (product_id, action, old_price, new_price, old_stock, new_stock, changed_at)
                    VALUES
                        (OLD.id, 'UPDATE', OLD.price, NEW.price, OLD.stock, NEW.stock, NOW());
                END IF;
            END");

        Execute(conn, "DROP TRIGGER IF EXISTS trg_products_audit_delete");
        Execute(conn, @"
            CREATE TRIGGER trg_products_audit_delete
            AFTER DELETE ON products
            FOR EACH ROW
            INSERT INTO product_audit
                (product_id, action, old_price, new_price, old_stock, new_stock, changed_at)
            VALUES
                (OLD.id, 'DELETE', OLD.price, NULL, OLD.stock, NULL, NOW())");

        Execute(conn, "DROP PROCEDURE IF EXISTS sp_registrar_venta");
        Execute(conn, @"
            CREATE PROCEDURE sp_registrar_venta(
                IN p_user_id INT,
                IN p_cash_session_id INT,
                IN p_payment_method VARCHAR(32),
                IN p_iva_rate DECIMAL(5,2),
                IN p_items JSON,
                OUT p_sale_id INT
            )
            BEGIN
                DECLARE v_subtotal DECIMAL(12,2) DEFAULT 0;
                DECLARE v_iva DECIMAL(12,2) DEFAULT 0;
                DECLARE v_total DECIMAL(12,2) DEFAULT 0;
                DECLARE v_sale_id INT DEFAULT 0;

                DECLARE EXIT HANDLER FOR SQLEXCEPTION
                BEGIN
                    ROLLBACK;
                    RESIGNAL;
                END;

                START TRANSACTION;

                IF p_iva_rate IS NULL OR p_iva_rate < 0 OR p_iva_rate > 100 THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'La tasa de IVA debe estar entre 0 y 100.';
                END IF;

                IF p_items IS NULL OR JSON_LENGTH(p_items) = 0 THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'La venta no tiene items.';
                END IF;

                IF p_cash_session_id IS NULL THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Debe abrir una caja antes de cobrar.';
                END IF;

                IF NOT EXISTS (
                    SELECT 1
                    FROM cash_sessions cs
                    WHERE cs.id = p_cash_session_id
                      AND cs.closed_at IS NULL
                      AND (p_user_id IS NULL OR cs.user_id = p_user_id)
                ) THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'La caja esta cerrada, no existe o no pertenece al usuario.';
                END IF;

                IF EXISTS (
                    SELECT 1
                    FROM JSON_TABLE(p_items, '$[*]' COLUMNS (
                        product_id INT PATH '$.product_id',
                        quantity INT PATH '$.quantity'
                    )) AS jt
                    LEFT JOIN products p ON p.id = jt.product_id
                    WHERE p.id IS NULL
                       OR jt.quantity IS NULL
                       OR jt.quantity <= 0
                       OR p.stock < jt.quantity
                ) THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Stock insuficiente o producto inexistente.';
                END IF;

                SELECT COALESCE(SUM(jt.quantity * jt.price), 0)
                  INTO v_subtotal
                  FROM JSON_TABLE(p_items, '$[*]' COLUMNS (
                      quantity INT PATH '$.quantity',
                      price DECIMAL(12,2) PATH '$.price'
                  )) AS jt;

                SET v_iva = ROUND(v_subtotal * p_iva_rate / 100, 2);
                SET v_total = v_subtotal + v_iva;

                IF v_subtotal <= 0 THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'El total de la venta debe ser mayor a 0.';
                END IF;

                INSERT INTO sales (user_id, cash_session_id, subtotal, iva_rate, iva_amount, total, payment_method, created_at)
                VALUES (p_user_id, p_cash_session_id, v_subtotal, p_iva_rate, v_iva, v_total, COALESCE(p_payment_method, ''), NOW());

                SET v_sale_id = LAST_INSERT_ID();

                INSERT INTO sale_items (sale_id, product_id, quantity, price_sold)
                SELECT v_sale_id, jt.product_id, jt.quantity, jt.price
                  FROM JSON_TABLE(p_items, '$[*]' COLUMNS (
                      product_id INT PATH '$.product_id',
                      quantity INT PATH '$.quantity',
                      price DECIMAL(12,2) PATH '$.price'
                  )) AS jt;

                UPDATE products p
                  JOIN JSON_TABLE(p_items, '$[*]' COLUMNS (
                      product_id INT PATH '$.product_id',
                      quantity INT PATH '$.quantity'
                  )) AS jt ON jt.product_id = p.id
                   SET p.stock = p.stock - jt.quantity;

                UPDATE cash_sessions
                   SET cash_sales = cash_sales + (CASE WHEN COALESCE(p_payment_method, '') = 'Efectivo' THEN v_total ELSE 0 END),
                       total_sales = total_sales + v_total
                 WHERE id = p_cash_session_id;

                UPDATE cash_sessions
                   SET expected_cash = opening_amount + cash_sales
                 WHERE id = p_cash_session_id;

                SET p_sale_id = v_sale_id;

                COMMIT;
            END");
    }

    private static void SeedDefaultAdmin(MySqlConnection conn)
    {
        using (var checkCmd = conn.CreateCommand())
        {
            checkCmd.CommandText = "SELECT COUNT(*) FROM users WHERE username = 'admin'";
            var count = Convert.ToInt64(checkCmd.ExecuteScalar());
            if (count > 0) return;
        }

        string passwordHash = PasswordHasher.HashPassword("admin123");

        using var insertCmd = conn.CreateCommand();
        insertCmd.CommandText = @"
            INSERT INTO users (username, password_hash, role, modules)
            VALUES (@username, @password_hash, @role, @modules)";
        insertCmd.Parameters.AddWithValue("@username", "admin");
        insertCmd.Parameters.AddWithValue("@password_hash", passwordHash);
        insertCmd.Parameters.AddWithValue("@role", "admin");
        insertCmd.Parameters.AddWithValue("@modules", "ventas,contabilidad,rrhh");

        insertCmd.ExecuteNonQuery();
    }

    private static void SeedCategories(MySqlConnection conn)
    {
        using (var checkCmd = conn.CreateCommand())
        {
            checkCmd.CommandText = "SELECT COUNT(*) FROM categories";
            var count = Convert.ToInt64(checkCmd.ExecuteScalar());
            if (count > 0) return;
        }

        var categories = new (string name, string color)[]
        {
            ("Abarrotes y Despensa",     "#475569"),
            ("Lacteos",                  "#0EA5E9"),
            ("Panaderia y Reposteria",   "#D97706"),
            ("Carnes y Embutidos",       "#DC2626"),
            ("Frutas y Verduras",        "#16A34A"),
            ("Bebidas",                  "#2563EB"),
            ("Snacks y Dulces",          "#EA580C"),
            ("Cuidado Personal",         "#0891B2"),
            ("Limpieza y Hogar",         "#64748B"),
        };

        using var insertCmd = conn.CreateCommand();
        insertCmd.CommandText = "INSERT INTO categories (name, icon, color) VALUES (@name, '', @color)";

        var nameParam = insertCmd.Parameters.Add("@name", MySqlDbType.VarChar);
        var colorParam = insertCmd.Parameters.Add("@color", MySqlDbType.VarChar);

        foreach (var (name, color) in categories)
        {
            nameParam.Value = name;
            colorParam.Value = color;
            insertCmd.ExecuteNonQuery();
        }
    }

    /// <summary>
    /// Inventario de demostración: 2 productos por categoría. Solo se carga si
    /// la tabla de productos está vacía, para no duplicar en cada arranque.
    /// </summary>
    private static void SeedDefaultProducts(MySqlConnection conn)
    {
        using (var checkCmd = conn.CreateCommand())
        {
            checkCmd.CommandText = "SELECT COUNT(*) FROM products";
            var count = Convert.ToInt64(checkCmd.ExecuteNonQuerySafe());
            if (count > 0) return;
        }

        var categoryIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        using (var catCmd = conn.CreateCommand())
        {
            catCmd.CommandText = "SELECT id, name FROM categories";
            using var reader = catCmd.ExecuteReader();
            while (reader.Read())
                categoryIds[reader.GetString(1)] = reader.GetInt32(0);
        }

        var products = new (string Category, string Name, string Description, string Barcode, decimal Price, int Stock, int MinStock)[]
        {
            ("Abarrotes y Despensa",   "Arroz 1kg",              "Arroz blanco grano largo",      "7500000000011", 18.50m, 40, 8),
            ("Abarrotes y Despensa",   "Frijol negro 1kg",       "Frijol negro seleccionado",     "7500000000028", 22.00m, 35, 8),
            ("Lacteos",                "Leche entera 1L",        "Leche entera pasteurizada",     "7500000000035", 24.90m, 30, 10),
            ("Lacteos",                "Queso fresco 250g",      "Queso fresco artesanal",        "7500000000042", 45.00m, 15, 5),
            ("Panaderia y Reposteria", "Pan de molde",           "Pan de molde blanco",           "7500000000059", 32.00m, 20, 5),
            ("Panaderia y Reposteria", "Galletas de soda",       "Galletas de soda paquete",      "7500000000066", 15.50m, 40, 10),
            ("Carnes y Embutidos",     "Pechuga de pollo 1kg",   "Pechuga de pollo fresca",       "7500000000073", 89.90m, 12, 4),
            ("Carnes y Embutidos",     "Jamon 250g",             "Jamón de cerdo en rebanadas",   "7500000000080", 38.50m, 18, 5),
            ("Frutas y Verduras",      "Manzana 1kg",            "Manzana roja fresca",           "7500000000097", 28.00m, 25, 6),
            ("Frutas y Verduras",      "Tomate 1kg",             "Tomate maduro",                 "7500000000103", 20.00m, 30, 6),
            ("Bebidas",                "Agua 1.5L",              "Agua purificada",               "7500000000110", 12.00m, 50, 12),
            ("Bebidas",                "Refresco cola 2L",       "Bebida gaseosa de cola",         "7500000000127", 35.00m, 24, 8),
            ("Snacks y Dulces",        "Papas fritas",           "Papas fritas saladas",           "7500000000134", 18.00m, 45, 10),
            ("Snacks y Dulces",        "Chocolate",              "Chocolate con leche",            "7500000000141", 22.00m, 35, 8),
            ("Cuidado Personal",       "Jabon de bano",          "Jabón de baño aroma lavanda",    "7500000000158", 16.50m, 28, 6),
            ("Cuidado Personal",       "Pasta dental",           "Pasta dental menta",             "7500000000165", 29.90m, 22, 6),
            ("Limpieza y Hogar",       "Detergente 1kg",         "Detergente en polvo",            "7500000000172", 42.00m, 20, 5),
            ("Limpieza y Hogar",       "Cloro 1L",               "Cloro desinfectante",            "7500000000189", 18.50m, 30, 8),
        };

        using var insertCmd = conn.CreateCommand();
        insertCmd.CommandText = @"
            INSERT INTO products (name, description, barcode, price, cost, stock, category_id, min_stock)
            VALUES (@name, @description, @barcode, @price, @cost, @stock, @category_id, @min_stock)";

        var nameParam = insertCmd.Parameters.Add("@name", MySqlDbType.VarChar);
        var descriptionParam = insertCmd.Parameters.Add("@description", MySqlDbType.VarChar);
        var barcodeParam = insertCmd.Parameters.Add("@barcode", MySqlDbType.VarChar);
        var priceParam = insertCmd.Parameters.Add("@price", MySqlDbType.Decimal);
        var costParam = insertCmd.Parameters.Add("@cost", MySqlDbType.Decimal);
        var stockParam = insertCmd.Parameters.Add("@stock", MySqlDbType.Int32);
        var categoryParam = insertCmd.Parameters.Add("@category_id", MySqlDbType.Int32);
        var minStockParam = insertCmd.Parameters.Add("@min_stock", MySqlDbType.Int32);

        foreach (var p in products)
        {
            if (!categoryIds.TryGetValue(p.Category, out var categoryId))
                continue;

            nameParam.Value = p.Name;
            descriptionParam.Value = p.Description;
            barcodeParam.Value = p.Barcode;
            priceParam.Value = p.Price;
            costParam.Value = Math.Round(p.Price * 0.7m, 2);
            stockParam.Value = p.Stock;
            categoryParam.Value = categoryId;
            minStockParam.Value = p.MinStock;
            insertCmd.ExecuteNonQuery();
        }
    }

    private static void SeedSettings(MySqlConnection conn)
    {
        var defaults = new (string Key, string Value)[]
        {
            ("business_name", "Safe-Sale"),
            ("business_address", "Dirección del negocio"),
            ("business_phone", ""),
            ("business_email", ""),
            ("business_tax_id", ""),
            ("business_slogan", "Sistema de Gestión de Supermercado"),
            ("currency_symbol", "$")
        };

        foreach (var (key, value) in defaults)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT IGNORE INTO settings (setting_key, setting_value) VALUES (@k, @v)";
            cmd.Parameters.AddWithValue("@k", key);
            cmd.Parameters.AddWithValue("@v", value);
            cmd.ExecuteNonQuery();
        }
    }
}

internal static class MySqlScalarExtensions
{
    public static long ExecuteNonQuerySafe(this MySqlCommand cmd)
    {
        return Convert.ToInt64(cmd.ExecuteScalar() ?? 0);
    }
}

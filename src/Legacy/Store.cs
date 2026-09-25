using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;

namespace Legacy
{
    /// <summary>
    /// Data access the way this codebase does it: raw ADO.NET, a connection string read
    /// from configuration at the point of use, synchronous calls, and DataTable-shaped
    /// results turned into dictionaries on the way out.
    ///
    /// It is left alone during the migration. The database is the part you do not move
    /// first, and both applications read the same tables while the transition is in
    /// progress — which is what makes the endpoints swappable one at a time.
    /// </summary>
    public static class Store
    {
        public static string ConnectionString
        {
            get
            {
                string fromEnvironment = Environment.GetEnvironmentVariable("SHOP_CONNECTION");
                if (!string.IsNullOrEmpty(fromEnvironment))
                {
                    return fromEnvironment;
                }

                return "Server=localhost;Database=LegacyShop;Trusted_Connection=True;TrustServerCertificate=True";
            }
        }

        public static List<Dictionary<string, object>> Query(string sql, params SqlParameter[] parameters)
        {
            List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();

            using (SqlConnection connection = new SqlConnection(ConnectionString))
            using (SqlCommand command = new SqlCommand(sql, connection))
            {
                if (parameters != null)
                {
                    command.Parameters.AddRange(parameters);
                }

                connection.Open();

                using (SqlDataReader reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        Dictionary<string, object> row = new Dictionary<string, object>();

                        for (int i = 0; i < reader.FieldCount; i++)
                        {
                            row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
                        }

                        rows.Add(row);
                    }
                }
            }

            return rows;
        }

        public static void Execute(string sql, params SqlParameter[] parameters)
        {
            using (SqlConnection connection = new SqlConnection(ConnectionString))
            using (SqlCommand command = new SqlCommand(sql, connection))
            {
                if (parameters != null)
                {
                    command.Parameters.AddRange(parameters);
                }

                connection.Open();
                command.ExecuteNonQuery();
            }
        }

        /// <summary>Creates the database and seeds it. Called once at startup.</summary>
        public static void EnsureCreated()
        {
            string master = ConnectionString.Replace("Database=LegacyShop", "Database=master");

            using (SqlConnection connection = new SqlConnection(master))
            using (SqlCommand command = new SqlCommand(
                "IF DB_ID('LegacyShop') IS NULL CREATE DATABASE [LegacyShop];", connection))
            {
                connection.Open();
                command.ExecuteNonQuery();
            }

            Execute(@"
                IF OBJECT_ID('dbo.Products') IS NULL
                BEGIN
                    CREATE TABLE dbo.Categories (
                        Id   int NOT NULL IDENTITY PRIMARY KEY,
                        Name nvarchar(80) NOT NULL
                    );

                    CREATE TABLE dbo.Products (
                        Id         int NOT NULL IDENTITY PRIMARY KEY,
                        CategoryId int NOT NULL REFERENCES dbo.Categories(Id),
                        Sku        varchar(32) NOT NULL,
                        Name       nvarchar(140) NOT NULL,
                        Price      decimal(10,2) NOT NULL,
                        InStock    int NOT NULL
                    );

                    INSERT INTO dbo.Categories (Name) VALUES
                        (N'Controllers'), (N'Sensors'), (N'Cabling'), (N'Enclosures');

                    INSERT INTO dbo.Products (CategoryId, Sku, Name, Price, InStock) VALUES
                        (1, 'CTRL-1000', N'PLC controller, 16 channel',  489.00, 12),
                        (1, 'CTRL-1200', N'PLC controller, 32 channel',  742.50,  4),
                        (2, 'SENS-2100', N'Temperature probe, -40..120C', 63.75, 88),
                        (2, 'SENS-2140', N'Humidity sensor, wall mount',  41.20, 51),
                        (3, 'CABL-3000', N'Shielded cable, 10m',          18.90, 340),
                        (4, 'ENCL-4020', N'Steel enclosure, IP66',       210.00,  17);
                END");
        }
    }
}

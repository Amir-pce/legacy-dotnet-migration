using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Net;
using System.Net.Http;
using System.Web.Http;

namespace Legacy
{
    /// <summary>
    /// Web API 2 controllers, written the way they were in 2016: synchronous, returning
    /// IHttpActionResult, data access called straight from the action, no dependency
    /// injection. Every response carries an X-Served-By header so it is visible which
    /// application answered a request once the proxy is in front of both.
    /// </summary>
    public class ProductsController : ApiController
    {
        [HttpGet, Route("api/products")]
        public IHttpActionResult List(string category = null)
        {
            string sql =
                "SELECT p.Id, p.Sku, p.Name, p.Price, p.InStock, c.Name AS Category " +
                "FROM dbo.Products p JOIN dbo.Categories c ON c.Id = p.CategoryId " +
                "WHERE (@category IS NULL OR c.Name = @category) " +
                "ORDER BY p.Sku";

            List<Dictionary<string, object>> rows = Store.Query(sql,
                new SqlParameter("@category", (object)category ?? DBNull.Value));

            return Ok(rows);
        }

        [HttpGet, Route("api/products/{id:int}")]
        public IHttpActionResult Get(int id)
        {
            string sql =
                "SELECT p.Id, p.Sku, p.Name, p.Price, p.InStock, c.Name AS Category " +
                "FROM dbo.Products p JOIN dbo.Categories c ON c.Id = p.CategoryId " +
                "WHERE p.Id = @id";

            List<Dictionary<string, object>> rows = Store.Query(sql, new SqlParameter("@id", id));

            if (rows.Count == 0)
            {
                return NotFound();
            }

            return Ok(rows[0]);
        }
    }

    public class CategoriesController : ApiController
    {
        [HttpGet, Route("api/categories")]
        public IHttpActionResult List()
        {
            string sql =
                "SELECT c.Id, c.Name, COUNT(p.Id) AS ProductCount " +
                "FROM dbo.Categories c LEFT JOIN dbo.Products p ON p.CategoryId = c.Id " +
                "GROUP BY c.Id, c.Name ORDER BY c.Name";

            return Ok(Store.Query(sql));
        }
    }

    public class StockController : ApiController
    {
        [HttpGet, Route("api/stock/low")]
        public IHttpActionResult Low(int threshold = 20)
        {
            string sql =
                "SELECT Id, Sku, Name, InStock FROM dbo.Products " +
                "WHERE InStock < @threshold ORDER BY InStock";

            return Ok(Store.Query(sql, new SqlParameter("@threshold", threshold)));
        }
    }

    public class HealthController : ApiController
    {
        [HttpGet, Route("api/health")]
        public IHttpActionResult Get()
        {
            Dictionary<string, object> body = new Dictionary<string, object>();
            body["application"] = "legacy";
            body["framework"] = ".NET Framework " + Environment.Version;
            return Ok(body);
        }
    }

    /// <summary>Stamps every response so the proxy's routing is visible from the outside.</summary>
    public class ServedByHandler : DelegatingHandler
    {
        protected override System.Threading.Tasks.Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, System.Threading.CancellationToken cancellationToken)
        {
            return base.SendAsync(request, cancellationToken).ContinueWith(task =>
            {
                HttpResponseMessage response = task.Result;
                response.Headers.Add("X-Served-By", "legacy-net48");
                return response;
            });
        }
    }
}

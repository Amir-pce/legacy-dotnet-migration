using System;
using System.Web.Http;
using Microsoft.Owin.Hosting;
using Newtonsoft.Json.Serialization;
using Owin;

namespace Legacy
{
    public class Startup
    {
        public void Configuration(IAppBuilder app)
        {
            HttpConfiguration config = new HttpConfiguration();

            config.MapHttpAttributeRoutes();
            config.MessageHandlers.Add(new ServedByHandler());

            // camelCase on the wire. The modern application has to match this exactly,
            // or a client cannot tell the two apart — which is the whole requirement.
            config.Formatters.JsonFormatter.SerializerSettings.ContractResolver =
                new CamelCasePropertyNamesContractResolver();
            config.Formatters.Remove(config.Formatters.XmlFormatter);

            app.UseWebApi(config);
        }
    }

    class Program
    {
        static void Main(string[] args)
        {
            string url = Environment.GetEnvironmentVariable("LEGACY_URL");
            if (string.IsNullOrEmpty(url))
            {
                url = "http://localhost:5301";
            }

            Console.WriteLine("Legacy  .NET Framework " + Environment.Version);
            Console.Write("preparing database... ");
            Store.EnsureCreated();
            Console.WriteLine("done");

            using (WebApp.Start<Startup>(url))
            {
                Console.WriteLine("listening on " + url);
                Console.WriteLine("press Ctrl+C to stop");

                // No generic host and no lifetime management in this era: the process
                // stays up because Main does not return.
                System.Threading.Thread.Sleep(System.Threading.Timeout.Infinite);
            }
        }
    }
}

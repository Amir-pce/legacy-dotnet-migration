using Modern.Migrated;

var builder = WebApplication.CreateBuilder(args);

// YARP sits in front of both applications. Anything not claimed by a migrated endpoint
// below is forwarded to the legacy process untouched.
builder.Services
    .AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();

// Marks responses this application produced. The legacy side sets the same header with
// its own value, so a caller can always see which one answered — that visibility is what
// makes a staged migration auditable instead of a leap of faith.
app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        if (!context.Response.Headers.ContainsKey("X-Served-By"))
        {
            context.Response.Headers["X-Served-By"] = "modern-net10";
        }
        return Task.CompletedTask;
    });

    await next();
});

app.MapGet("/api/health", (IConfiguration config) => Results.Ok(new
{
    application = "modern",
    framework = $".NET {Environment.Version}",
    migrated = config.GetSection("Migration:Routes").Get<string[]>() ?? []
}));

// ---------------------------------------------------------------- migrated so far

app.MapMigratedProducts();

// ---------------------------------------------------------------- everything else

// Registered last, so a migrated route above always wins. Removing a route from the
// legacy application is a separate step, taken once the traffic has been watched for
// a while — nothing here depends on the old code being deleted first.
app.MapReverseProxy();

app.Run();

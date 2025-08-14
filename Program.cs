

using OpenTelemetry.Resources;
using OpenTelemetry.Logs;
using Scalar.AspNetCore;
using Microsoft.Extensions.Options;


var builder = WebApplication.CreateBuilder(args);
builder.Services.Configure<LoggingRedactionSettings>(
    builder.Configuration.GetSection("LoggingRedaction")
);
// Add OpenTelemetry logging with console exporter
builder.Logging.ClearProviders();

builder.Logging.AddOpenTelemetry(options =>
{
    options.SetResourceBuilder(ResourceBuilder.CreateDefault().AddService("RedactionLoggerService"));
     options.AddProcessor(sp =>
    {
        var opts = sp.GetRequiredService<IOptions<LoggingRedactionSettings>>();
        return new DestructureAndRedactProcessorLazy(opts);
    });
    options.AddConsoleExporter();
   
});

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();


var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseHttpsRedirection();


// In-memory user store
var users = new List<User>();


// Create
app.MapPost("/users", (User user, ILoggerFactory loggerFactory) => {
    var logger = loggerFactory.CreateLogger("UserEndpoints");
    user.Id = users.Count > 0 ? users.Max(u => u.Id) + 1 : 1;
    users.Add(user);
    logger.LogInformation("User created: {@User}", user);
    return Results.Created($"/users/{user.Id}", user);
});

// Read all
app.MapGet("/users", (ILoggerFactory loggerFactory) => {
    var logger = loggerFactory.CreateLogger("UserEndpoints");
    logger.LogInformation("Fetching all users. Count: {Count}", users.Count);
    var user = new
    {
        Id = 123,
        Name = "Alice",
        Email = "alice@example.com",
        Password = "my-secret-pass"
    };
    logger.LogInformation("Processing user {@User}", user);
    logger.LogInformation("Processing order {Order}",
    new {
        Id = 123,
        Customer = new {
            Name = "Alice",
            Password = "my-secret-pass"
        },
        ApiKey = "123456",
        Token = "xyz"
    });

    return users;
});

// Read by id
app.MapGet("/users/{id}", (int id, ILoggerFactory loggerFactory) => {
    var logger = loggerFactory.CreateLogger("UserEndpoints");
    var user = users.FirstOrDefault(u => u.Id == id);
    if (user is not null)
    {
        logger.LogInformation("User found: {@User}", user);
        return Results.Ok(user);
    }
    else
    {
        logger.LogWarning("User with id {Id} not found.", id);
        return Results.NotFound();
    }
});

// Update
app.MapPut("/users/{id}", (int id, User updatedUser, ILoggerFactory loggerFactory) => {
    var logger = loggerFactory.CreateLogger("UserEndpoints");
    var user = users.FirstOrDefault(u => u.Id == id);
    if (user is null)
    {
        logger.LogWarning("User with id {Id} not found for update.", id);
        return Results.NotFound();
    }
    user.Name = updatedUser.Name;
    user.Email = updatedUser.Email;
    logger.LogInformation("User updated: {@User}", user);
    return Results.Ok(user);
});

// Delete
app.MapDelete("/users/{id}", (int id) => {
    var user = users.FirstOrDefault(u => u.Id == id);
    if (user is null) return Results.NotFound();
    users.Remove(user);
    return Results.NoContent();
});

app.Run();

record User
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
}

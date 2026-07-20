using AccountService.Data;
using AccountService.Endpoints;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AccountServiceDbContext>(options =>
    options.UseInMemoryDatabase("AccountServiceDb"));

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

var app = builder.Build();

var logPath = Path.Combine(AppContext.BaseDirectory, "AccountService.log");

app.Use(async (context, next) =>
{
    var traceId = context.Request.Headers["X-Trace-Id"].FirstOrDefault();
    if (string.IsNullOrWhiteSpace(traceId))
    {
        traceId = Guid.NewGuid().ToString("N");
    }

    context.TraceIdentifier = traceId;
    context.Request.Headers["X-Trace-Id"] = traceId;
    context.Response.Headers["X-Trace-Id"] = traceId;
    context.Items["TraceId"] = traceId;

    var logEntry = $"{DateTimeOffset.UtcNow:O} | TraceId={traceId} | Method={context.Request.Method} | Path={context.Request.Path}{Environment.NewLine}";
    await File.AppendAllTextAsync(logPath, logEntry);

    await next();
});

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "AccountService API v1");
        options.RoutePrefix = string.Empty;
    });
}

app.UseCors();

app.MapAccountEndpoints();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AccountServiceDbContext>();
    db.Database.EnsureCreated();
}

app.Run();

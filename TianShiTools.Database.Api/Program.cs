using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using TianShiTools.Database.Api;
using TianShiTools.Database.Api.GameVersion;
using TianShiTools.Database.Endfield.Extensions;

var builder = WebApplication.CreateBuilder(args);

var path = Environment.GetEnvironmentVariable("ENDFIELD_TABLE_CFG_PATH")
           ?? throw new ArgumentException("Environment variable ENDFIELD_TABLE_CFG_PATH is not defined");

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
builder.Services.AddOutputCache();
await builder.Services.AddAllDataTable(path);
builder.Services.AddSingleton<DataTableList>();
builder.Services.AddSingleton<GameVersionService>();
builder.Services.AddMemoryCache();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

var tables = app.Services.GetRequiredService<DataTableList>();
var versions = app.Services.GetRequiredService<GameVersionService>();

app.MapGet("/table/{table}", ([FromRoute] string table, HttpContext context) =>
{
    var data = JsonSerializer.SerializeToUtf8Bytes(tables.GetTableKeys(table));
    return !tables.HasTable(table)
        ? Results.Ok()
        : Results.NotFound();
});

app.Run();

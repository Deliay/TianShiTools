using Microsoft.AspNetCore.Mvc;
using TianShiTools.Database.Api;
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

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

var tables = app.Services.GetRequiredService<DataTableList>();

app.MapGet("/table/{table}", ([FromRoute] string table, HttpContext context) =>
{
    !tables.HasTable(table) 
        ? Results.Ok(tables.GetTableKeys(table)) 
        : Results.NotFound()
}).WithName("GetWeatherForecast");

app.Run();

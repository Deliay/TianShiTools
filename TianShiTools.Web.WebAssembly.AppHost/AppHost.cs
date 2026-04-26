using Projects;

var builder = DistributedApplication.CreateBuilder(args);

builder.AddProject<TianShiTools_Web_WebAssembly>("wasm-web-dev");

builder.Build().Run();
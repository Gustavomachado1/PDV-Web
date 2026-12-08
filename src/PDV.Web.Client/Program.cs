using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using PDV.Web.Client.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.Services.AddScoped<OfflineSaleQueue>();
await builder.Build().RunAsync();

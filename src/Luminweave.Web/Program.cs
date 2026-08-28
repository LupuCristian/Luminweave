using Luminweave.Web;
using Luminweave.Web.Services;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped(sp => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
builder.Services.AddScoped<BrowserBridge>();
builder.Services.AddScoped<IBrowserStorage>(services => services.GetRequiredService<BrowserBridge>());
builder.Services.AddScoped<IBrowserEffects>(services => services.GetRequiredService<BrowserBridge>());
builder.Services.AddScoped<GameSession>();

await builder.Build().RunAsync();

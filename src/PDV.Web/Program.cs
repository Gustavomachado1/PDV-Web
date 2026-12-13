using PDV.Web.Components;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using PDV.Web.Autenticacao;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents()
    .AddInteractiveWebAssemblyComponents();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<CatalogoApiClient>();
builder.Services.AddScoped<EstoqueApiClient>();
builder.Services.AddScoped<ComercialApiClient>();
builder.Services.AddScoped<CaixaApiClient>();
builder.Services.AddScoped<PdvApiClient>();
builder.Services.AddScoped<RelatorioApiClient>();
builder.Services.AddScoped<PromocaoApiClient>();
builder.Services.AddScoped<IaConsultivaApiClient>();
builder.Services.AddSingleton<ITicketStore, ArmazenamentoTicketAutenticacao>();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "__Host-PdvWeb.Session";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.Path = "/";
        options.LoginPath = "/login";
        options.SlidingExpiration = false;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.Redirect("/login?erro=expirada");
            return Task.CompletedTask;
        };
    });
builder.Services
    .AddOptions<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme)
    .Configure<ITicketStore>((options, ticketStore) => options.SessionStore = ticketStore);
builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddHttpClient("PdvApi", client =>
{
    var endereco = builder.Configuration["Api:BaseUrl"]
        ?? throw new InvalidOperationException("A configuração 'Api:BaseUrl' não foi definida.");
    client.BaseAddress = new Uri(endereco, UriKind.Absolute);
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
else
{
    app.UseWebAssemblyDebugging();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapAutenticacaoEndpoints();
app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(PDV.Web.Client.Components.PdvConnectionStatus).Assembly);

app.Run();

using Umbraco.Headless.DeliveryApi;
using Umbraco.Headless.MemberAuth;
using Umbraco.Headless.SiteEditing;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

#if DEBUG
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);
#endif

builder.Services.AddDeliveryApiCors(builder.Configuration);
builder.Services.AddMemberAuth(builder.Configuration);
builder.Services.AddSiteEditing();

builder.CreateUmbracoBuilder()
    .AddBackOffice()
    .AddWebsite()
    .AddDeliveryApi()
    .AddComposers()
    .Build();

WebApplication app = builder.Build();

app.UseDeliveryApiPipeline();
app.UseMemberAuthPipeline();

await app.BootUmbracoAsync();

app.UseHttpsRedirection();

app.UseUmbraco()
    .WithMiddleware(u =>
    {
        u.UseBackOffice();
        u.UseWebsite();
    })
    .WithEndpoints(u =>
    {
        u.UseBackOfficeEndpoints();
        u.UseWebsiteEndpoints();
    });

await app.RunAsync();

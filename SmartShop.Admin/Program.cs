using Microsoft.AspNetCore.Authentication.Cookies;
using SmartShop.Admin;
using SmartShop.Devices;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorPages();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "SmartShop.Admin";
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
        options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
        options.SlidingExpiration = false;
    });
builder.Services.AddAuthorization();

string databasePath = builder.Configuration["SmartShop:DatabasePath"]
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SmartShop", "smartshop.db");
var database = new AdminDatabase(databasePath);
database.Initialize(
    File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "schema.sql")),
    builder.Configuration["SmartShop:AdminEmail"],
    builder.Configuration["SmartShop:AdminPassword"]);

var alarm = new AlarmController(Path.Combine(AppContext.BaseDirectory, "Data", "alarm_controller.txt"));
alarm.ReadData();
builder.Services.AddSingleton(database);
builder.Services.AddSingleton(alarm);
builder.Services.AddSingleton<CommandPipeline>();

var app = builder.Build();
if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();
app.MapRazorPages();
app.Run();

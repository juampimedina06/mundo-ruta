using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;
using MundoRuta.BD.Datos;
using MundoRuta.BD.Datos.Entity;
using MundoRuta.Repositorio;
using MundoRuta.Repositorio.Repositorios;
using MundoRuta.Server.Client.Infraestructura;
using MundoRuta.Server.Client.Pages;
using MundoRuta.Server.Components;
using MundoRuta.Server.Servicios;
using MundoRuta.Servicios.Notificaciones;
using MundoRuta.Servicios.Realtime;
using MundoRuta.Servicios.ServiciosHTTP;
using MundoRuta.Servicios.Sesion;

var builder = WebApplication.CreateBuilder(args);

string connectionString = builder.Configuration.GetConnectionString("ConnSqlServer")
    ?? throw new InvalidOperationException("No existe la conexión con la base de datos.");

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("ConnSqlServer")));

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents()
    .AddInteractiveWebAssemblyComponents();

builder.Services.AddSignalR();

#region Servicios
builder.Services.AddSwaggerGen(); //esto es para documentar la API
builder.Services.AddControllersWithViews();// Agregar servicios para controladores y vistas
builder.Services.AddRazorPages();// Agregar servicios para páginas Razor

builder.Services.AddScoped(sp =>
{
    var navigationManager = sp.GetRequiredService<NavigationManager>();
    return new HttpClient { BaseAddress = new Uri(navigationManager.BaseUri) };
}); // Agregar un servicio HttpClient con la dirección base de la aplicación web
#endregion



#region Inyeccion de dependencias
builder.Services.AddScoped<IUsuarioRepositorio, UsuarioRepositorio>();
builder.Services.AddScoped<IViajeRepositorio, ViajeRepositorio>();
builder.Services.AddScoped<IChoferRepositorio, ChoferRepositorio>();
builder.Services.AddScoped<IVehiculoRepositorio, VehiculoRepositorio>();
builder.Services.AddScoped<IServicioRepositorio, ServicioRepositorio>();
builder.Services.AddScoped<ICalificacionRepositorio, CalificacionRepositorio>();
builder.Services.AddScoped<ICargaRepositorio, CargaRepositorio>();
builder.Services.AddScoped<IChatRepositorio, ChatRepositorio>();
builder.Services.AddScoped<IMensajeRepositorio, MensajeRepositorio>();
builder.Services.AddScoped<IOfertaViajeRepositorio, OfertaViajeRepositorio>();
builder.Services.AddScoped<IConfiguracionSistemaRepositorio, ConfiguracionSistemaRepositorio>();
builder.Services.AddScoped<ILiquidacionRepositorio, LiquidacionRepositorio>();
builder.Services.AddScoped<INotificacionRepositorio, NotificacionRepositorio>();
builder.Services.AddScoped<INotificacionEmisor, NotificacionEmisor>();
builder.Services.AddSingleton<IUbicacionViajeStore, UbicacionViajeStore>();
builder.Services.AddScoped<IHttpServices, HttpServices>();
builder.Services.AddScoped<SesionEstado>();
builder.Services.AddScoped<INotificacionServicio, NotificacionServicio>();
builder.Services.AddScoped<IViajeHubService, ViajeHubService>();
builder.Services.AddScoped<SesionPersistencia>();
builder.Services.AddScoped<GrupoRolHubCoordinador>();
#endregion



var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseWebAssemblyDebugging();
    app.UseSwagger();
    app.UseSwaggerUI();
}
else
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseRouting();// Habilitar el enrutamiento de la aplicación

app.UseAntiforgery();

app.MapHub<MundoRuta.Server.Hubs.ViajeHub>("/hubs/viaje");
app.MapRazorPages();
app.MapControllers();// Mapear los controladores a las rutas correspondientes

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(MundoRuta.Server.Client._Imports).Assembly);

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (!db.Usuarios.Any(u => u.Rol == "Admin"))
    {
        db.Usuarios.Add(new Usuario
        {
            Nombre = "Administrador",
            Apellido = "Sistema",
            Email = "admin@mundoruta.com",
            Password = "Admin123!",
            Telefono = "",
            FechaRegistro = DateTime.Now,
            Estado = "APROBADO",
            Rol = "Admin",
            Cuit = "",
            RazonSocial = ""
        });
        db.SaveChanges();
    }
}

app.Run();

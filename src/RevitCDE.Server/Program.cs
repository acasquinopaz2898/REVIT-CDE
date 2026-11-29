using System;
using System.IO;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using RevitCDE.Core.Interfaces;
using RevitCDE.Server.Repositories;
using RevitCDE.Server.Services;

var builder = WebApplication.CreateBuilder(args);

// Soporte automático para variable PORT en la nube (Railway, Render, Fly.io, Cloud Run)
var cloudPort = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(cloudPort) && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{cloudPort}");
}

// 1. Configurar inyección de dependencias
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<ICdeRepository, JsonFileCdeRepository>();
builder.Services.AddSingleton<IStorageService, LocalStorageService>();
builder.Services.AddSingleton<ClientAuthService>();
builder.Services.AddSingleton<BcfExportService>();
builder.Services.AddSingleton<BcfImportService>();

builder.Services.AddControllers(options =>
{
    options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
});
builder.Services.AddOpenApi();

// Configurar límites de Kestrel para admitir modelos RVT grandes (hasta 1 GB)
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = 1073741824; // 1 GB
});

// Permitir subida de archivos grandes (.rvt)
builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = 1073741824; // 1 GB
});

// 2. Política de CORS abierta para desarrollo y frontend Vite/Web
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

var app = builder.Build();

// 3. Pipeline de middleware
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});
app.UseCors("AllowAll");

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Servir archivos estáticos de la interfaz web (wwwroot/federation.html)
app.UseDefaultFiles();
app.UseStaticFiles();

// Servir archivos estáticos del almacenamiento (ej. geometrías 3D web glTF/GLB)
string storagePath = builder.Configuration["CdeStorage:RootPath"] ?? "cde_storage";
string absStoragePath = Path.IsPathRooted(storagePath)
    ? storagePath
    : Path.Combine(AppContext.BaseDirectory, storagePath);

if (!Directory.Exists(absStoragePath))
{
    Directory.CreateDirectory(absStoragePath);
}

// Bloquear descarga directa de archivos nativos .rvt / secretos vía /api/storage (seguridad Portal Cliente)
app.Use(async (context, next) =>
{
    var path = context.Request.Path.Value ?? string.Empty;
    if (path.StartsWith("/api/storage", StringComparison.OrdinalIgnoreCase) &&
        (path.EndsWith(".rvt", StringComparison.OrdinalIgnoreCase) ||
         path.EndsWith(".rfa", StringComparison.OrdinalIgnoreCase) ||
         path.Contains(".client_portal_secret", StringComparison.OrdinalIgnoreCase) ||
         path.EndsWith("metadata.json", StringComparison.OrdinalIgnoreCase)))
    {
        context.Response.StatusCode = 403;
        await context.Response.WriteAsync("Acceso denegado: la descarga directa de archivos nativos está bloqueada.");
        return;
    }
    await next();
});

var contentTypeProvider = new FileExtensionContentTypeProvider();
contentTypeProvider.Mappings[".glb"] = "model/gltf-binary";
contentTypeProvider.Mappings[".gltf"] = "model/gltf+json";
contentTypeProvider.Mappings[".frag"] = "application/octet-stream";
contentTypeProvider.Mappings[".json"] = "application/json";

app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(absStoragePath),
    RequestPath = "/api/storage",
    ContentTypeProvider = contentTypeProvider,
    ServeUnknownFileTypes = false
});

app.MapControllers();

// URL amigable con el nombre del proyecto para clientes: /p/nombre-del-proyecto
app.MapGet("/p/{slug}", async (HttpContext ctx, IWebHostEnvironment env) =>
{
    string clientHtmlPath = Path.Combine(env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot"), "client.html");
    if (!File.Exists(clientHtmlPath))
    {
        return Results.NotFound("Portal cliente no encontrado.");
    }
    ctx.Response.ContentType = "text/html; charset=utf-8";
    await ctx.Response.SendFileAsync(clientHtmlPath);
    return Results.Empty;
});

// Endpoint de diagnóstico rápido de salud
app.MapGet("/", () => Results.Ok(new
{
    System = "Revit OpenBIM CDE Server",
    Status = "Healthy",
    Version = "1.0.0",
    TimestampUtc = System.DateTime.UtcNow,
    Documentation = "docs/QMS/"
}));

app.Run();

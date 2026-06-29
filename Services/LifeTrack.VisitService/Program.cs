// ============================================================
// VisitService.API / Program.cs
// Authentication removed from service level entirely.
// Gateway (Ocelot) handles JWT validation before forwarding.
// All endpoints use [AllowAnonymous] in the controller.
// ============================================================

using LifeTrack.Shared.Data;
using LifeTrack.VisitService.Repositories;
using LifeTrack.VisitService.Repositories.Interfaces;
using LifeTrack.VisitService.Services;
using LifeTrack.VisitService.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddMemoryCache();

builder.Services.AddDbContext<LifeTrackDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddScoped<IVisitRepository, VisitRepository>();
builder.Services.AddScoped<IVisitService,
    LifeTrack.VisitService.Services.VisitService>();

builder.Services.AddCors(options =>
    options.AddPolicy("AllowAll", policy =>
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader()));

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseCors("AllowAll");
app.MapControllers();
app.Run();
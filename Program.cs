
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using SecureChat.Api.Data;
using SecureChat.Api.DSA;
using SecureChat.Api.Hubs;
using SecureChat.Api.Services;
using SecureChat.Api.Swagger;

var builder = WebApplication.CreateBuilder(args);
string configuredUrls = builder.Configuration["urls"] ?? string.Empty;
bool hasHttpsEndpoint = !string.IsNullOrWhiteSpace(builder.Configuration["https_port"]) ||
    configuredUrls
    .Split(';', StringSplitOptions.RemoveEmptyEntries)
    .Any(url => Uri.TryCreate(url, UriKind.Absolute, out Uri? address) &&
                address.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase));

builder.Services.AddControllers();
builder.Services.AddSignalR();
builder.Services.AddEndpointsApiExplorer();

string[] allowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>() ?? Array.Empty<string>();

builder.Services.AddCors(options => options.AddPolicy("Frontend", policy =>
    policy
        .WithOrigins(allowedOrigins)
        .AllowAnyHeader()
        .AllowAnyMethod()
        .AllowCredentials()));

builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "SecureChat API",
        Version = "v1",
        Description = """
            JWT-authenticated account, conversation, message, presence, and WebRTC configuration APIs.

            **SignalR hub:** connect to `/hubs/chat` with the bearer token. Hub methods are `SendMessage`,
            `Typing`, `InitiateFileTransfer`, `SendWebRtcOffer`, `SendWebRtcAnswer`, `SendIceCandidate`,
            and `CompleteP2PFileTransfer`. Client events include `ReceiveMessage`, `UserTyping`,
            `UserPresenceChanged`, `ReceiveWebRtcOffer`, `ReceiveWebRtcAnswer`, and `ReceiveIceCandidate`.
            A completed P2P transfer records file metadata only; file bytes travel directly between peers.
            """
    });
    options.TagActionsBy(apiDescription =>
    {
        string? controller = apiDescription.ActionDescriptor.RouteValues["controller"];
        string category = controller switch
        {
            "Auth" => "Authentication",
            "Conversations" => "Conversations",
            "User" or "Users" => "Users",
            "WebRtc" => "WebRTC & Presence",
            _ => "Other"
        };

        return new[] { category };
    });
    options.OrderActionsBy(apiDescription => apiDescription.RelativePath);
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "Bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter your JWT token."
    });
    options.OperationFilter<AuthorizeOperationFilter>();
});

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection")));

// Module 1 + Module 2 Services
builder.Services.AddSingleton<IRateLimiter, TokenBucketRateLimiter>();
builder.Services.AddSingleton<IPresenceTracker, PresenceTracker>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IConversationService, ConversationService>();
builder.Services.AddScoped<IMessageService, MessageService>();

var jwtSettings = builder.Configuration.GetSection("Jwt");
byte[] keyBytes = Encoding.UTF8.GetBytes(jwtSettings["Key"]!);

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSettings["Issuer"],
            ValidAudience = jwtSettings["Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(keyBytes)
        };

        // Allow SignalR WebSocket handshake to pass JWT via query string
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs/chat"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "SecureChat API v1");
        options.RoutePrefix = "swagger";
        options.DocExpansion(Swashbuckle.AspNetCore.SwaggerUI.DocExpansion.List);
        options.DisplayRequestDuration();
        options.EnableDeepLinking();
        options.EnableFilter();
    });
}

if (hasHttpsEndpoint)
{
    app.UseHttpsRedirection();
}
app.UseStaticFiles(); // Serves wwwroot/chat-test.html

app.UseCors("Frontend");
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHub<ChatHub>("/hubs/chat");

app.Run();
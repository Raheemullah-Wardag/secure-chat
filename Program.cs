
using System.Text;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using SecureChat.Api.Data;
using SecureChat.Api.DSA;
using SecureChat.Api.Hubs;
using SecureChat.Api.Services;
using SecureChat.Api.Services.Email;
using SecureChat.Api.Services.Storage;
using SecureChat.Api.Swagger;
using SecureChat.Api.Workers;
DotNetEnv.Env.Load();



var builder = WebApplication.CreateBuilder(args);
builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = 524_288_000;
});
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

            ## P2P file transfer (SignalR)

            The file-transfer operations are methods on the authenticated SignalR hub, not HTTP endpoints.
            They therefore cannot be invoked with Swagger's **Try it out**. Connect to `/hubs/chat` with the
            JWT access token, then invoke the hub methods below. For browser clients, pass the token using
            SignalR's `accessTokenFactory`.

            ### Hub methods

            | Method | Arguments, in order | Result |
            | --- | --- | --- |
            | `InitiateFileTransfer` | `conversationId` (UUID), `targetUserId` (integer), `fileName` (string), `fileSizeBytes` (integer, 1-100000000), `contentType` (string) | `{ accepted, transferId, peerOnline, reason }` |
            | `SendWebRtcOffer` | `conversationId` (UUID), `targetUserId` (integer), `transferId` (UUID), `sdpOffer` (string) | No result |
            | `SendWebRtcAnswer` | `conversationId` (UUID), `targetUserId` (integer), `transferId` (UUID), `sdpAnswer` (string) | No result |
            | `SendIceCandidate` | `conversationId` (UUID), `targetUserId` (integer), `transferId` (UUID), `candidateJson` (JSON string) | No result |
            | `CompleteP2PFileTransfer` | `conversationId` (UUID), `transferId` (UUID), `fileName` (string), `fileSizeBytes` (integer), `contentType` (string) | No result; broadcasts the recorded file message |

            A transfer is rejected when the recipient is offline or metadata is invalid. Both users must be
            participants in the conversation. File bytes do **not** pass through this API or the hub; after
            signaling, peers exchange chunks over a WebRTC data channel. Completion stores the file metadata
            in chat history, not the file contents.

            ### Hub events received by clients

            - `ReceiveWebRtcOffer`: `{ conversationId, senderId, transferId, sdpOffer }`
            - `ReceiveWebRtcAnswer`: `{ conversationId, senderId, transferId, sdpAnswer }`
            - `ReceiveIceCandidate`: `{ conversationId, senderId, transferId, candidateJson }`
            - `ReceiveMessage`: the normal message object; completed file messages have `type: File` and include
              `fileName`, `fileSizeBytes`, `contentType`, and `transferId`.
            - `UserPresenceChanged`: `{ userId, isOnline }`

            ### Related HTTP endpoints

            These can be tested here with **Try it out** and a bearer token:

            - `POST /api/Files/upload` uploads a multipart fallback file, creates a file message, and sends
              offline email notifications. `ttlMinutes` is optional (1-10080); omit it to use the configured
              `Storage:DefaultTtlMinutes`.
            - `GET /api/Files/{fileId}/download` downloads a stored file if the requester participates in the
              conversation and the file has not expired.
            - `GET /api/WebRtc/ice-servers` returns the STUN/TURN configuration.
            - `GET /api/WebRtc/presence` returns online user IDs.
            - `GET /api/WebRtc/presence/{userId}` checks one user's status.
            - `GET /api/Conversations` returns all conversations ordered by latest backend activity.
            - `GET /api/Conversations/recent` returns only the authenticated user's LRU-cached recent conversations.
            - `GET /api/Conversations/cache-stats` returns the authenticated user's recent-conversation LRU
              cache capacity, hit/miss/eviction metrics, and conversation ordering.

            ### Testing an actual P2P transfer

            Swagger cannot act as both WebRTC peers. Use the frontend in two separate browser sessions, sign
            in as two users who share a conversation, ensure both are online, and send a file from one session.
            Confirm the recipient receives it and can download it. Both sessions must be able to establish a
            WebRTC connection; networks that block direct connectivity may require a TURN server.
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
            "Files" => "Fallback File Storage",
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
builder.Services.AddSingleton<IConversationCacheService, ConversationCacheService>();
builder.Services.AddSingleton<IMessageBufferService, MessageBufferService>();

builder.Services.AddScoped<IAuthService, AuthService>();

builder.Services.AddScoped<IConversationService, ConversationService>();
builder.Services.AddSingleton<IMessageBufferService, MessageBufferService>();
builder.Services.AddScoped<IMessageService, MessageService>();

// Module 4 fallback storage services
builder.Services.AddSingleton<IStorageClient, S3CompatibleStorageClient>();
builder.Services.AddScoped<IEmailService, MailKitEmailService>();
builder.Services.AddScoped<IFileService, FileService>();
builder.Services.AddHostedService<ExpiryWorker>();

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
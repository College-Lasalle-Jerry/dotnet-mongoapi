using System.Security.Claims;
using System.Text;
using MongoApi.Dtos;
using MongoApi.Models;
using MongoApi.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using MongoDB.Driver;

var builder = WebApplication.CreateBuilder(args);
// Bind Kestrel to port 8080 for local runs and container runs.
builder.WebHost.UseUrls("http://0.0.0.0:8080");

// Services
builder.Services.AddSingleton<MongoDbService>();
builder.Services.AddSingleton<JwtService>();
builder.Services.AddSingleton<PasswordService>();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var jwtKey = builder.Configuration["Jwt:Key"]!;
var jwtIssuer = builder.Configuration["Jwt:Issuer"]!;
var jwtAudience = builder.Configuration["Jwt:Audience"]!;

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
        };
    });

builder.Services.AddAuthorization();

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => Results.Ok("API is running"));

// REGISTER
app.MapPost("/auth/register", async (
    RegisterDto dto,
    MongoDbService mongoDb,
    PasswordService passwordService) =>
{
    var existingUser = await mongoDb.Users.Find(x => x.Email == dto.Email).FirstOrDefaultAsync();
    if (existingUser is not null)
        return Results.BadRequest(new { message = "Email already exists" });

    var user = new User
    {
        Name = dto.Name,
        Email = dto.Email.ToLower().Trim(),
        PasswordHash = passwordService.HashPassword(dto.Password)
    };

    await mongoDb.Users.InsertOneAsync(user);

    return Results.Created($"/users/{user.Id}", new
    {
        user.Id,
        user.Name,
        user.Email
    });
});

// LOGIN
app.MapPost("/auth/login", async (
    LoginDto dto,
    MongoDbService mongoDb,
    PasswordService passwordService,
    JwtService jwtService) =>
{
    var user = await mongoDb.Users.Find(x => x.Email == dto.Email.ToLower().Trim()).FirstOrDefaultAsync();

    if (user is null || !passwordService.VerifyPassword(dto.Password, user.PasswordHash))
        return Results.Unauthorized();

    var token = jwtService.GenerateToken(user);

    return Results.Ok(new
    {
        token,
        user = new
        {
            user.Id,
            user.Name,
            user.Email
        }
    });
});

// PROTECTED PROFILE
app.MapGet("/me", async (ClaimsPrincipal claims, MongoDbService mongoDb) =>
{
    var userId = claims.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(userId))
        return Results.Unauthorized();

    var user = await mongoDb.Users.Find(x => x.Id == userId).FirstOrDefaultAsync();
    if (user is null)
        return Results.NotFound();

    return Results.Ok(new UserProfileDto(user.Id!, user.Name, user.Email));
})
.RequireAuthorization();

// CRUD GROUP - PROTECTED
// All routes in this group require a valid JWT access token.
var todos = app.MapGroup("/todos").RequireAuthorization();

// GET ALL TODOS FOR LOGGED-IN USER
todos.MapGet("/", async (ClaimsPrincipal claims, MongoDbService mongoDb) =>
{
    // Read the current user id from the JWT claim set by the authentication middleware.
    var userId = claims.FindFirstValue(ClaimTypes.NameIdentifier);
    // Query only the current user's todos so one user cannot read another user's data.
    var items = await mongoDb.Todos.Find(x => x.UserId == userId).ToListAsync();
    // Return the user's todo list as 200 OK.
    return Results.Ok(items);
});

// GET SINGLE TODO
todos.MapGet("/{id}", async (string id, ClaimsPrincipal claims, MongoDbService mongoDb) =>
{
    // Read the current user id from the JWT claims.
    var userId = claims.FindFirstValue(ClaimTypes.NameIdentifier);

    // Fetch one todo by id, but also enforce ownership with UserId.
    var item = await mongoDb.Todos
        .Find(x => x.Id == id && x.UserId == userId)
        .FirstOrDefaultAsync();

    // If no matching owned todo exists, return 404; otherwise return the todo.
    return item is null ? Results.NotFound() : Results.Ok(item);
});

// CREATE TODO
todos.MapPost("/", async (TodoItem dto, ClaimsPrincipal claims, MongoDbService mongoDb) =>
{
    // Read the authenticated user's id from JWT.
    var userId = claims.FindFirstValue(ClaimTypes.NameIdentifier);

    // Build a new TodoItem from the request body.
    // NOTE: Input validation for title/description is not implemented yet.
    var item = new TodoItem
    {
        Title = dto.Title,
        Description = dto.Description,
        IsCompleted = dto.IsCompleted,
        // Force owner to the authenticated user regardless of request payload.
        UserId = userId!
    };

    // Persist the new todo in MongoDB.
    await mongoDb.Todos.InsertOneAsync(item);
    // Return 201 Created with the created entity.
    return Results.Created($"/todos/{item.Id}", item);
});

// UPDATE TODO
todos.MapPut("/{id}", async (string id, TodoItem dto, ClaimsPrincipal claims, MongoDbService mongoDb) =>
{
    // Read the authenticated user's id from JWT.
    var userId = claims.FindFirstValue(ClaimTypes.NameIdentifier);

    // Build the update definition for fields allowed to be changed.
    // NOTE: Input validation for title/description/isCompleted is not implemented yet.
    var update = Builders<TodoItem>.Update
        .Set(x => x.Title, dto.Title)
        .Set(x => x.Description, dto.Description)
        .Set(x => x.IsCompleted, dto.IsCompleted);

    // Update only if the todo id exists and belongs to the current user.
    var result = await mongoDb.Todos.UpdateOneAsync(
        x => x.Id == id && x.UserId == userId,
        update);

    // If nothing matched, either id does not exist or user does not own it.
    return result.MatchedCount == 0 ? Results.NotFound() : Results.Ok(new { message = "Updated" });
});

// DELETE TODO
todos.MapDelete("/{id}", async (string id, ClaimsPrincipal claims, MongoDbService mongoDb) =>
{
    // Read authenticated user id from JWT.
    var userId = claims.FindFirstValue(ClaimTypes.NameIdentifier);

    // Delete only if the todo id belongs to the current user.
    var result = await mongoDb.Todos.DeleteOneAsync(x => x.Id == id && x.UserId == userId);

    // Return 404 when no owned record was found; otherwise return success message.
    return result.DeletedCount == 0 ? Results.NotFound() : Results.Ok(new { message = "Deleted" });
});

app.Run();
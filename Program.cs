using System.ComponentModel.DataAnnotations;
using UserManagementAPI.Middleware;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

// Add global error handling early in the pipeline
app.UseMiddleware<ExceptionHandlerMiddleware>();

// Custom rate limiting (Fixed Window) that stops spammers early
app.UseMiddleware<FixedWindowRateLimitingMiddleware>();

// Add endpoint metrics middleware
app.UseMiddleware<EndpointMetricsMiddleware>();

// Add simple token-based authentication middleware
app.UseMiddleware<TokenAuthenticationMiddleware>();

// Add request/response logging middleware
app.UseMiddleware<RequestResponseLoggingMiddleware>();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

// Simple in-memory database
var users = new List<User>
{
    new User(1, "Kari Nordmann", "kari.nordmann@eksempel.no"),
    new User(2, "Ola Halvorsen", "ola.h@eksempel.no"),
    new User(3, "Per Gynt", "per.gynt@eksempel.no")
};

// 1. CREATE: Add a new user
app.MapPost("/users", (User user) =>
{
    var errors = new Dictionary<string, string[]>();

    // Validate Name
    if (string.IsNullOrWhiteSpace(user.Name))
        errors.Add(nameof(user.Name), ["Name is required."]);

    // Validate Email
    if (string.IsNullOrWhiteSpace(user.Email) || !new EmailAddressAttribute().IsValid(user.Email))
        errors.Add(nameof(user.Email), ["Please enter a valid email-adress."]);

    // Return 400 Bad Request with structured error message if validation fails
    if (errors.Count > 0)
        return Results.ValidationProblem(errors);

    // Check if email already exists
    if (users.Any(u => u.Email.Equals(user.Email, StringComparison.OrdinalIgnoreCase)))
        return Results.Conflict(new { Message = "A user with this email address already exists." });

    var newId = users.Count > 0 ? users.Max(u => u.Id) + 1 : 1;
    var newUser = user with { Id = newId }; // Ensure we set the correct Id
    users.Add(newUser);
    
    return Results.Created($"/users/{newUser.Id}", newUser);
});

// 2. READ: Get all users
app.MapGet("/users", () => users);

// 3. READ: Get a specific user by ID
app.MapGet("/users/{id:int}", (int id) =>
{
    var user = users.FirstOrDefault(u => u.Id == id);
    
    // Return 404 with error message if id doesn't exist
    return user is not null 
        ? Results.Ok(user) 
        : Results.NotFound(new { Message = $"User with ID {id} was not found." });
});

// 4. UPDATE: Update an existing user
app.MapPut("/users/{id:int}", (int id, User updatedUser) =>
{
    var errors = new Dictionary<string, string[]>();

    if (string.IsNullOrWhiteSpace(updatedUser.Name))
        errors.Add(nameof(updatedUser.Name), ["Name is required."]);

    if (string.IsNullOrWhiteSpace(updatedUser.Email) || !new EmailAddressAttribute().IsValid(updatedUser.Email))
        errors.Add(nameof(updatedUser.Email), ["A valid email address is required."]);

    if (errors.Count > 0)
        return Results.ValidationProblem(errors);

    var index = users.FindIndex(u => u.Id == id);
    if (index == -1) 
        return Results.NotFound(new { Message = $"User with ID {id} was not found." });

    // Check if new email is in use by another account
    if (users.Any(u => u.Id != id && u.Email.Equals(updatedUser.Email, StringComparison.OrdinalIgnoreCase)))
        return Results.Conflict(new { Message = "Another user with this email address already exists." });

    users[index] = updatedUser with { Id = id };
    return Results.NoContent();
});

// 5. DELETE: Delete a user
app.MapDelete("/users/{id:int}", (int id) =>
{
    var index = users.FindIndex(u => u.Id == id);
    if (index == -1) 
        return Results.NotFound(new { Message = $"User with ID {id} was not found." });

    users.RemoveAt(index);
    return Results.NoContent();
});

app.Run();

// Our "User" record
public record User(int Id, string Name, string Email);


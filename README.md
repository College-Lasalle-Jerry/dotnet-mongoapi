# MongoApi (ASP.NET Core + MongoDB + JWT)

This project is a Minimal API built with ASP.NET Core.  
It provides:

- User registration and login
- JWT-based authentication
- A protected Todo CRUD API
- MongoDB persistence

## Codebase overview

- `Program.cs`  
  Main entry point. Configures services, JWT auth, Swagger, and maps all endpoints.

- `Services/MongoDbService.cs`  
  Creates the MongoDB connection and exposes typed collections (`Users`, `Todos`).

- `Services/JwtService.cs`  
  Generates JWT tokens after successful login.

- `Services/PasswordService.cs`  
  Hashes passwords with BCrypt and verifies passwords at login.

- `Models/User.cs`  
  MongoDB user document model.

- `Models/TodoItem.cs`  
  MongoDB todo document model with `UserId` ownership.

- `Dtos/RegisterDto.cs`, `Dtos/LoginDto.cs`, `Dtos/UserProfileDto.cs`  
  Request/response payload contracts for auth and profile routes.

## API endpoints

### Public endpoints

- `GET /` - Health check ("API is running")
- `POST /auth/register` - Create a user
- `POST /auth/login` - Login and receive JWT

### Protected endpoints (Bearer token required)

- `GET /me` - Current user profile
- `GET /todos/` - List current user's todos
- `GET /todos/{id}` - Get a single owned todo
- `POST /todos/` - Create a todo for current user
- `PUT /todos/{id}` - Update an owned todo
- `DELETE /todos/{id}` - Delete an owned todo

## How Todo CRUD works

All todo routes are grouped in `Program.cs`:

`var todos = app.MapGroup("/todos").RequireAuthorization();`

This means:

1. Every route under `/todos` requires a valid JWT.
2. The API reads the user id from the JWT claim: `ClaimTypes.NameIdentifier`.
3. Mongo queries always include `x.UserId == userId` for data ownership.

### Request flow for each Todo route

- **GET `/todos/`**  
  Reads current user id from token, fetches todos where `UserId` matches, returns list.

- **GET `/todos/{id}`**  
  Reads user id, fetches by both `id` and `UserId`.  
  If not found, returns `404`.

- **POST `/todos/`**  
  Reads user id, creates a new `TodoItem`, forces `UserId` to current user, inserts into Mongo, returns `201`.

- **PUT `/todos/{id}`**  
  Reads user id, builds update definition (`Title`, `Description`, `IsCompleted`), updates by `id + UserId`.  
  If nothing matched, returns `404`.

- **DELETE `/todos/{id}`**  
  Reads user id, deletes by `id + UserId`.  
  If nothing deleted, returns `404`.

## Validation: where it happens today

Current validation is mostly **implicit**, not full model validation.

- **Auth validation**
  - JWT token validation happens in `Program.cs` under `.AddJwtBearer(...)`.
  - Protected route access is enforced with `.RequireAuthorization()`.

- **Ownership validation**
  - Todo access is restricted by query filters (`x.UserId == userId`) in every todo route.

- **Credential validation**
  - Password check happens in login route via `PasswordService.VerifyPassword(...)`.

- **What is missing**
  - No DataAnnotations/FluentValidation for request bodies.
  - No explicit checks for empty title/description format in Todo create/update.
  - No global validation middleware.

## Run locally (without Docker)

1. Update `appsettings.json` with your MongoDB values:
   - `MongoDb:ConnectionString`
   - `MongoDb:DatabaseName`
   - `Jwt:Key`, `Jwt:Issuer`, `Jwt:Audience`
2. Restore and run:

```bash
dotnet restore
dotnet run
```

3. API runs on:

- `http://localhost:8080`

4. Swagger UI:

- `http://localhost:8080/swagger`

## Docker deployment

This repo includes a `Dockerfile` that publishes and runs the app on port `8080`.

### Build image

```bash
docker build -t mongoapi:latest .
```

### Run container (host port 8080 -> container port 8080)

```bash
docker run --name mongoapi \
  -p 8080:8080 \
  -e ASPNETCORE_ENVIRONMENT=Production \
  -e MongoDb__ConnectionString="your-mongodb-connection-string" \
  -e MongoDb__DatabaseName="minimal_jwt_api" \
  -e Jwt__Key="replace-with-strong-secret-key" \
  -e Jwt__Issuer="MinimalJwtMongoApi" \
  -e Jwt__Audience="MinimalJwtMongoApiUsers" \
  mongoapi:latest
```

After starting the container:

- API: `http://localhost:8080`
- Swagger: `http://localhost:8080/swagger`

## Docker quick commands

### Run the Docker image in detached mode on port 8080

```bash
docker run -d --name mongoapi-test -p 8080:8080 mongoapi:latest
```

### Stop the container

```bash
docker stop mongoapi-test
```

### Check container logs

```bash
docker logs -f mongoapi-test
```

### Stop container and prune unused volumes

```bash
docker stop mongoapi-test
docker volume prune -f
```

## Notes for production

- Do not store real secrets in `appsettings.json`.
- Use environment variables or a secret manager.
- Add request validation (DataAnnotations or FluentValidation).
- Add tests for auth and todo ownership edge cases.

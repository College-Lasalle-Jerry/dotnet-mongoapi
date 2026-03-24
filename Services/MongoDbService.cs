using MongoApi.Models;
using MongoDB.Driver;

namespace MongoApi.Services;

public class MongoDbService
{
    public IMongoCollection<User> Users { get; }
    public IMongoCollection<TodoItem> Todos { get; }

    public MongoDbService(IConfiguration configuration)
    {
        var connectionString = configuration["MongoDb:ConnectionString"];
        var databaseName = configuration["MongoDb:DatabaseName"];

        var client = new MongoClient(connectionString);
        var database = client.GetDatabase(databaseName);

        Users = database.GetCollection<User>("users");
        Todos = database.GetCollection<TodoItem>("todos");
    }
}
using System.Data;
using System.Data.Common;
using MySqlConnector;
using Npgsql;

namespace CaptionExtracter;

public static class Database
{
    public static bool IsPostgres(IConfiguration config) => string.Equals(config["Database:Provider"], "Postgres", StringComparison.OrdinalIgnoreCase);

    public static DbConnection Connect(IConfiguration config)
    {
        var value=config.GetConnectionString("Database");
        if(string.IsNullOrWhiteSpace(value)) throw new AppError(503,"尚未設定資料庫連線。請參閱 README。");
        return IsPostgres(config) ? new NpgsqlConnection(PostgresConnectionString(value)) : new MySqlConnection(value);
    }

    public static string PostgresConnectionString(string value)
    {
        if(!value.StartsWith("postgres://",StringComparison.OrdinalIgnoreCase) && !value.StartsWith("postgresql://",StringComparison.OrdinalIgnoreCase))
            return new NpgsqlConnectionStringBuilder(value).ConnectionString;
        if(!Uri.TryCreate(value,UriKind.Absolute,out var uri) || string.IsNullOrEmpty(uri.Host) || string.IsNullOrEmpty(uri.UserInfo))
            throw new AppError(503,"PostgreSQL 連線設定格式不正確。");
        var credentials=uri.UserInfo.Split(':',2);
        // Neon URLs may request sslmode=require. VerifyFull also validates the server identity.
        return new NpgsqlConnectionStringBuilder {
            Host=uri.Host, Port=uri.IsDefaultPort ? 5432 : uri.Port,
            Username=Uri.UnescapeDataString(credentials[0]), Password=credentials.Length==2 ? Uri.UnescapeDataString(credentials[1]) : "",
            Database=Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')), SslMode=SslMode.VerifyFull,
            Timeout=30, CommandTimeout=30, MaxPoolSize=10
        }.ConnectionString;
    }

    public static DbCommand Command(string sql, DbConnection connection)
    {
        var command=connection.CreateCommand();command.CommandText=sql;return command;
    }

    public static void AddValue(this DbCommand command,string name,object? value)
    {
        var parameter=command.CreateParameter();parameter.ParameterName=name;parameter.Value=value ?? DBNull.Value;
        if(value is null) parameter.DbType=DbType.String;
        command.Parameters.Add(parameter);
    }

    public static bool IsDuplicate(DbException error) => error is MySqlException {Number:1062} or PostgresException {SqlState:"23505"};
}

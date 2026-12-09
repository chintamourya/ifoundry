using System.Data.Common;
using Microsoft.Data.SqlClient;

namespace RateAnalyser.Api.Data;

public interface IDbConnectionFactory
{
    Task<DbConnection> OpenAsync();
}

public class SqlConnectionFactory : IDbConnectionFactory
{
    private readonly string _connectionString;

    public SqlConnectionFactory(IConfiguration config)
    {
        _connectionString = config.GetConnectionString("RateAnalyser")
            ?? throw new InvalidOperationException("Connection string 'RateAnalyser' is missing.");
    }

    public async Task<DbConnection> OpenAsync()
    {
        var conn = new SqlConnection(_connectionString);
        try
        {
            await conn.OpenAsync();
            return conn;
        }
        catch
        {
            await conn.DisposeAsync();
            throw;
        }
    }
}

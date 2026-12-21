using Microsoft.Data.SqlClient;

namespace RoomIQ.Data;

// Each Dapper operation owns a short-lived connection from SqlClient's pool.
public sealed class SqlConnectionFactory(string connectionString)
{
    public SqlConnection Create() => new(connectionString);
}

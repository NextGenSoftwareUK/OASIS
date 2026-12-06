using MySqlConnector;
using NextGenSoftware.OASIS.API.Providers.PlanetScaleOASIS;

var stage = "fixture";
try
{
    var password = Environment.GetEnvironmentVariable("OASIS_VITESS_READER");
    var id = Guid.Parse(Environment.GetEnvironmentVariable("OASIS_VITESS_PROBE") ?? "");
    var config = new MySqlConnectionStringBuilder
    {
        Server = "vitess-owned", Port = 15306, Database = "oasis", UserID = "oasis_reader",
        Password = password, SslMode = MySqlSslMode.VerifyFull, SslCa = "/run/oasis-vitess-ca.pem",
        Pooling = false, Pipelining = false, ConnectionTimeout = 10
    }.ConnectionString;
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
    await using var connection = new MySqlConnection(config);
    stage = "TLS connect";
    await connection.OpenAsync(deadline.Token);
    stage = "exact SQL projection";
    await using var command = new MySqlCommand(
        "SELECT id,data_json FROM oasis_holons WHERE id=@id AND is_deleted=0 LIMIT 2", connection);
    command.Parameters.AddWithValue("id", id.ToString("D"));
    await using var reader = await command.ExecuteReaderAsync(deadline.Token);
    if (!await reader.ReadAsync(deadline.Token) || reader.GetString(0) != id.ToString("D"))
        throw new InvalidDataException("The exact SQL projection did not match the requested fixture key.");
    stage = "text length and codec";
    if (reader.GetChars(1, 0, null, 0, 0) == 0 || reader.GetString(1).Length == 0 ||
        await reader.ReadAsync(deadline.Token))
        throw new InvalidDataException("The SQL projection did not return one complete document.");

    stage = "packaged PlanetScale activation";
    var provider = new PlanetScaleQuerySource(config, id);
    var result = await provider.ActivateQuerySourceAsync(deadline.Token);
    if (result.IsError || !result.Result || !provider.IsProviderActivated)
        throw result.Exception ?? new InvalidDataException("The packaged query source did not activate.");
    Console.WriteLine("Packaged PlanetScale native activation passed.");
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine($"PlanetScale native probe stage={stage}");
    for (var cause = error; cause != null; cause = cause.InnerException)
    {
        if (cause is MySqlException sql)
            Console.Error.WriteLine($"{sql.GetType().Name} SQLSTATE={sql.SqlState}, native code={sql.Number}");
        else
            Console.Error.WriteLine(cause.GetType().Name);
    }
    return 1;
}

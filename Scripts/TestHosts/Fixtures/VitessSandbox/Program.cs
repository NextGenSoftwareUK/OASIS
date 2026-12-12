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

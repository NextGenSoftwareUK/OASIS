namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Aura
{
    /// <summary>
    /// Compatibility entry point for Neo4j Aura connections. Storage, networking and driver
    /// ownership belong to the canonical Neo4j provider; this project does not fork them.
    /// </summary>
    public class Neo4jOASIS : global::NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Neo4jOASIS
    {
        public Neo4jOASIS(string host, string username, string password)
            : base(host, username, password)
        {
        }
    }

    /// <summary>Retained source-level enum; storage queries use Core's metadata match contract.</summary>
    public enum MetaDataMatchMode
    {
        And,
        Or
    }
}

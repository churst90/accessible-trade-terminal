namespace AccessibleTrader.Relay
{
    /// <summary>
    /// The relay's settings, read from the <c>Relay</c> configuration section (the environment
    /// variables <c>Relay__DataRoot</c> and so on). Nothing here has a default that opens anything up:
    /// no key means no token is accepted, no secret means the internal path is off.
    /// </summary>
    public sealed class RelayOptions
    {
        /// <summary>The folder that holds relay.db.</summary>
        public string DataRoot { get; init; } = "";
        /// <summary>The website's token public key file (a JWK, or a JSON object with a "keys" array).</summary>
        public string TokenPublicKeyPath { get; init; } = "";
        /// <summary>The secret shared with the website for the internal notices.</summary>
        public string InternalSecret { get; init; } = "";
        /// <summary>The loopback port to listen on when nothing else says where.</summary>
        public int Port { get; init; } = 33388;

        /// <summary>A secret shorter than this is treated as not set.</summary>
        public const int MinSecretLength = 32;

        public static RelayOptions From(IConfiguration c)
        {
            var s = c.GetSection("Relay");
            return new RelayOptions
            {
                DataRoot = s["DataRoot"] ?? "",
                TokenPublicKeyPath = s["TokenPublicKeyPath"] ?? "",
                InternalSecret = s["InternalSecret"] ?? "",
                Port = int.TryParse(s["Port"], out int p) && p is > 0 and < 65536 ? p : 33388,
            };
        }

        public bool InternalEnabled => InternalSecret.Length >= MinSecretLength;
    }
}

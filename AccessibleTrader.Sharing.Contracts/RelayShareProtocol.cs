namespace AccessibleTrader.Sharing.Contracts
{
    /// <summary>
    /// What the relay's share rooms allow. The first four are the website's own limits
    /// (<c>SharedChartHub</c>), repeated here because the relay cannot reference the website; a test
    /// pins that the numbers are equal. The last three are the relay's own.
    /// </summary>
    public static class RelayShareLimits
    {
        public const int MaxSharesPerOwner = 20;
        public const int MaxViewers = 200;
        public const int MaxChangesPerWindow = 30;
        public static readonly TimeSpan ChangeWindow = TimeSpan.FromSeconds(10);
        public const int LogLinesKept = 300;
        public const int MaxLogLine = 500;
        public const int MaxOwnerName = 30;

        /// <summary>A snapshot holds at most this many bars (the length of <c>bars.time</c>).</summary>
        public const int MaxSnapshotBars = 5000;
        /// <summary>A snapshot frame (start or snapshot) is at most this many bytes.</summary>
        public const int MaxSnapshotBytes = 8 * 1024 * 1024;
        /// <summary>Any other frame from the owner (an update) is at most this many bytes.</summary>
        public const int MaxUpdateFrameBytes = 256 * 1024;
        /// <summary>The recipe kept with a share (what "Copy to my charts" rebuilds from).</summary>
        public const int MaxRecipeBytes = 64 * 1024;
        /// <summary>The first frame on the owner's socket (the token goes in it).</summary>
        public const int MaxHelloBytes = 8 * 1024;
    }

    /// <summary>
    /// The frame names on the relay's share sockets. Every frame is one JSON object
    /// <c>{"type": ..., "seq": ...}</c>. The relay treats a share's document and an update's payload as
    /// opaque JSON: it checks the size, that it is an object, and (for a snapshot) the length of
    /// <c>bars.time</c>, and passes the rest on untouched.
    /// </summary>
    public static class RelayShareProtocol
    {
        // Owner to relay (wss /relay/v1/owner). The first frame must be hello.
        public const string Hello = "hello";          // {type,seq,token}                         -> hello {ok,name,eligible,shares,limits}
        public const string Auth = "auth";            // {type,seq,token}  renew the token         -> auth {ok}
        public const string Ping = "ping";            // {type,seq}                                -> pong
        public const string Start = "start";          // {type,seq,recipe,snapshot,line?}          -> started {id}
        public const string Snapshot = "snapshot";    // {type,seq,id,snapshot,line?}              -> ack
        public const string Update = "update";        // {type,seq,id,payload,line?}               -> ack
        public const string Stop = "stop";            // {type,seq,id}                             -> stopped {id}
        public const string NewLink = "new-link";     // {type,seq,id}                             -> started {id,replaces}

        // Relay to owner.
        public const string Pong = "pong";
        public const string Ack = "ack";
        public const string Started = "started";
        public const string Stopped = "stopped";
        public const string Error = "error";          // {type,seq,code,message}
        public const string Ended = "ended";          // {type,id,takenDown}: a share of yours was taken down

        // Relay to a follower (wss /internal/shares/{id}/follow), and the body of GET /internal/shares/{id}.
        // Follower frames: snapshot, update, owner, stopped. seq counts per share; a gap means refetch.
        public const string Owner = "owner";          // {type,seq,online,since}

        public static class Codes
        {
            public const string Unauthorized = "unauthorized";
            public const string NotYours = "not-yours";
            public const string NotEligible = "not-eligible";
            public const string LimitShares = "limit-shares";
            public const string LimitRate = "limit-rate";
            public const string TooLarge = "too-large";
            public const string BadFrame = "bad-frame";
        }
    }
}

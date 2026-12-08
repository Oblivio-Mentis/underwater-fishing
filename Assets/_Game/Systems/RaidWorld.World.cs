using System;
using FishNet.Object.Synchronizing;

namespace Raid
{
    // The campaign seed of the first location. The server owns it in the team save; every peer
    // builds the same coast from it, and the server alone places creatures and salvage on it.
    public sealed partial class RaidWorld
    {
        private readonly SyncVar<int> worldSeed = new();
        public int WorldSeed => worldSeed.Value;
        // Only the server publishes the target after placement, habitat and collision-dependent setup.
        readonly SyncVar<int> publishedDepth = new();
        internal int PublishedDepth => publishedDepth.Value;

        // True when this campaign received its seed now and must be saved once it is complete.
        bool StartWorld()
        {
            bool minted = false;
            if (team.worldSeed == 0)
            {
                do team.worldSeed = Guid.NewGuid().GetHashCode(); while (team.worldSeed == 0);
                minted = true;
            }
            int seed = team.worldSeed;
            // QA fixtures may pin a coast without touching the campaign.
            string[] args = Environment.GetCommandLineArgs();
            int pinned = Array.IndexOf(args, "-raid-world-seed");
            if (pinned >= 0 && pinned + 1 < args.Length && int.TryParse(args[pinned + 1], out int fixedSeed) && fixedSeed != 0) seed = fixedSeed;
            worldSeed.Value = seed;
            Nereid.ProceduralReef.Active?.RequestBuild(seed);
            return minted;
        }

        bool GeneratingWorld => Nereid.ProceduralReef.Active && worldSeed.Value != 0 &&
            Nereid.ProceduralReef.Active.CompletedSeed != worldSeed.Value;

        void WatchWorldSeed()
        {
            worldSeed.OnChange += OnWorldSeed;
            if (!IsServerInitialized && worldSeed.Value != 0) Nereid.ProceduralReef.Active?.RequestBuild(worldSeed.Value);
        }

        void UnwatchWorldSeed() => worldSeed.OnChange -= OnWorldSeed;

        void OnWorldSeed(int previous, int next, bool asServer)
        {
            if (asServer || IsServerInitialized || next == 0) return;
            ClearSeabedSalvageActorsOnly();
            Nereid.ProceduralReef.Active?.RequestBuild(next);
            RefreshSeabedClientActors();
        }
    }
}

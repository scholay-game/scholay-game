#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using Unity.Networking.Transport;
using UnityEngine;

namespace ScholayGame
{
    /// A slow or lossy network on this machine, for the checks: -lanDelay, -lanJitter, -lanLoss.
    internal static class LanSimulatedDriver
    {
        static int delay, jitter, loss;

        internal static void Configure()
        {
            string[] args = LaunchArgs.Get();
            int Read(string key,int ceiling)
            {
                int i = Array.IndexOf(args,key);
                return i >= 0 && i+1 < args.Length && int.TryParse(args[i+1],out int n) ? Mathf.Clamp(n,0,ceiling) : 0;
            }
            delay = Read("-lanDelay", 3000); jitter = Read("-lanJitter", 3000); loss = Read("-lanLoss", 100);
            if (delay+jitter+loss == 0) return;
            Debug.Log($"[LAN] UTP outgoing packet simulation delay={delay}ms jitter={jitter}ms loss={loss}%");
        }

        internal static void Apply(ref NetworkSettings settings)
        {
            if (delay+jitter+loss != 0)
                settings.WithNetworkSimulatorParameters(sendPacketLossPercent:loss,sendDelayMS:(uint)delay,sendJitterMS:(uint)jitter);
        }
    }
}
#endif

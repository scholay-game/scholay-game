#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport;
using UnityEngine;

namespace ScholayGame
{
    internal sealed class LanSimulatedDriver : INetworkStreamDriverConstructor
    {
        readonly int delay, jitter, loss;
        LanSimulatedDriver(int delay,int jitter,int loss) { this.delay=delay; this.jitter=jitter; this.loss=loss; }

        internal static void Configure()
        {
            string[] args = Environment.GetCommandLineArgs();
            int Read(string key,int ceiling)
            {
                int i = Array.IndexOf(args,key);
                return i >= 0 && i+1 < args.Length && int.TryParse(args[i+1],out int n) ? Mathf.Clamp(n,0,ceiling) : 0;
            }
            int delay = Read("-lanDelay", 3000), jitter = Read("-lanJitter", 3000), loss = Read("-lanLoss", 100);
            if (delay+jitter+loss == 0) return;
            UnityTransport.s_DriverConstructor = new LanSimulatedDriver(delay,jitter,loss);
            Debug.Log($"[LAN] UTP outgoing packet simulation delay={delay}ms jitter={jitter}ms loss={loss}%");
        }

        public void CreateDriver(UnityTransport transport, out NetworkDriver driver, out NetworkPipeline unreliable,
            out NetworkPipeline unreliableSequenced, out NetworkPipeline reliable)
        {
            var settings = transport.GetDefaultNetworkSettings();
            settings.WithNetworkSimulatorParameters(sendPacketLossPercent:loss,sendDelayMS:(uint)delay,sendJitterMS:(uint)jitter);
            driver = NetworkDriver.Create(new UDPNetworkInterface(),settings);
            transport.GetDefaultPipelineConfigurations(ref driver,out var a,out var b,out var c);
            unreliable=driver.CreatePipeline(a); unreliableSequenced=driver.CreatePipeline(b); reliable=driver.CreatePipeline(c);
        }
    }
}
#endif

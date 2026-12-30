using System;

namespace ScholayGame
{
    /// 第 7 阶段房间线, co-op: the room's own messages (room.*). The host judges the rooms' play (挑战房的条件 …) and says
    /// so; guests show it. A guest's E at a room's thing reaches the host as input (DrivePlayers → RoomProp.Interact).
    public sealed partial class LanWorld
    {
        /// The host: a room message to every guest.
        internal static void ShareRoom(string kind, string json, bool reliable = true)
        {
            if (!Current || !LanSession.Active || !LanSession.IsHost) return;
            LanSession.Broadcast(kind, json, reliable);
        }

        /// A guest: the host's word about the room's play.
        void ReceiveRoom(string kind, string json)
        {
            if (LanSession.IsHost || !baseline) return;
            if (string.Equals(kind, "room.challenge", StringComparison.Ordinal)) ChallengeRoom.Receive(json);
            else if (string.Equals(kind, "room.chest", StringComparison.Ordinal)) ChestRoom.Receive(json);
            else if (string.Equals(kind, "room.supply", StringComparison.Ordinal)) SupplyRoom.Receive(json);
            else if (string.Equals(kind, "room.pupils", StringComparison.Ordinal)) CagedPupilRoom.Receive(json);
            else if (string.Equals(kind, "room.fun", StringComparison.Ordinal)) FunPlay.Receive(json);
        }
    }
}

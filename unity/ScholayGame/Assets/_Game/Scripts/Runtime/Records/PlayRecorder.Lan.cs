using UnityEngine;

namespace ScholayGame
{
    /// The recorder's ears on the connection (LanSession.Rejoin.cs) and the chat (LanChat.cs).
    public sealed partial class PlayRecorder
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Listen()
        {
            seatsTold = true;
            LanSession.SeatDropped -= Dropped; LanSession.SeatDropped += Dropped;
            LanSession.SeatReturned -= Returned; LanSession.SeatReturned += Returned;
            LanChat.Said -= Heard; LanChat.Said += Heard;
        }

        static void Heard(LanChatLine line) =>
            line.noted = Said(line.id, line.seat, line.character, line.text, line.when, line.mine, LanSession.Rejoining || LanSession.Quiet > .3f);

        static void Dropped(LanSeatNote note) => Told("lost", note);
        static void Returned(LanSeatNote note) => Told("back", note);

        /// The host writes everybody's comings and goings, a guest its own. The address in the note is not for the record.
        static void Told(string what, LanSeatNote note)
        {
            if (!On || !self.host && note.seat != LanSession.LocalSeat) return;
            Safe(() => self.Seat(what, note.seat, note.reason, note.left, note.away));
        }
    }
}

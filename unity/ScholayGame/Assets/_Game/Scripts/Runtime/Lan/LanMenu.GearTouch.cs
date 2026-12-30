using UnityEngine;

namespace ScholayGame
{
    // 装备页在手指下：没有悬停，所以点一下先看这件的说明，再点一下（或点下面的键）才穿上、卸下、卖掉；丢弃也是一个键。
    public sealed partial class LanMenu
    {
        int gearPicked = -1;          // the piece a finger has tapped once: a worn index, or 1000 + backpack index
        RectTransform gearTouchRow;

        /// The first tap on a piece only shows it. A worn piece that a waiting backpack piece goes in place of answers at once.
        bool GearPick(int f)
        {
            if (!PadInHand.Touch || gearPicked == f) return false;
            var bag = LocalGear;
            if (f < 1000 && gearSelected >= 0 && bag != null && f < bag.worn.Count && SameSlot(gearSelected, bag.worn[f])) return false;
            GameAudio.Play(GameAudio.Cue.UiFocus);
            gearPicked = f;
            FocusGear(f);
            GearTouchRow();
            return true;
        }

        /// What can be done with the tapped piece, under the worn cells.
        void GearTouchRow()
        {
            if (gearTouchRow) { gearTouchRow.gameObject.SetActive(false); Destroy(gearTouchRow.gameObject); }
            var bag = LocalGear;
            if (!PadInHand.Touch || bag == null || gearPicked < 0) return;
            bool inPack = gearPicked >= 1000;
            int index = inPack ? gearPicked - 1000 : gearPicked;
            if (index >= (inPack ? bag.pack.Count : bag.worn.Count)) return;
            var page0 = panel;
            panel = gearTouchRow = Box(page0, "手指键", 34, GearTop + 24 + 5 * GearStep + 58, 4 * GearStep + 8, 56);
            float w = (gearTouchRow.sizeDelta.x - 8) / 2;
            bool sells = inPack && gearSelling && GearLevel && GearLevel.GearStall;
            Button(sells ? "卖掉" : !inPack ? "卸下" : gearSelected == index ? "选要换下的" : "穿上", 0, 0, w, () => { if (inPack) PackClicked(index); else WornClicked(index); }, height: 56, fontSize: 22);
            if (inPack && !sells)
                Button("丢弃", w + 8, 0, w, () =>
                {
                    GearSound(DropGear(index), GameAudio.Cue.UiBack);
                    gearFocus = -1; gearSelected = -1;
                    Draw();
                }, enabled: CanDiscardHere, height: 56, fontSize: 22);
            panel = page0;
        }
    }
}

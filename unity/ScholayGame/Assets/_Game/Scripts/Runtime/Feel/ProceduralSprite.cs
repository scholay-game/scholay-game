using UnityEngine;

namespace ScholayGame
{
    /// Assigns a procedural sprite in edit and play mode (placeholders that survive scene saves).
    [ExecuteAlways, RequireComponent(typeof(SpriteRenderer))]
    public class ProceduralSprite : MonoBehaviour
    {
        public SpriteFactory.Kind kind = SpriteFactory.Kind.Square;
        void OnEnable() => GetComponent<SpriteRenderer>().sprite = SpriteFactory.Get(kind);
    }
}

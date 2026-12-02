using UnityEngine;

namespace ScholayGame
{
    /// The attached shield follows its owner's feet and draws on both sides of the owner's body.
    [DefaultExecutionOrder(400)]
    public sealed class BuckShieldOrbit : MonoBehaviour
    {
        [SerializeField] SpriteRenderer ownerBody;
        SpriteRenderer farPanel, nearPanel, glint;

        public void Bind(Transform feet, SpriteRenderer body)
        {
            transform.SetParent(feet, false);
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;
            ownerBody = body;
            Apply();
        }

        void Awake()
        {
            farPanel = transform.Find("ShieldFar").GetComponent<SpriteRenderer>();
            nearPanel = transform.Find("ShieldNear").GetComponent<SpriteRenderer>();
            glint = transform.Find("ShieldGlint").GetComponent<SpriteRenderer>();
        }

        void OnTransformParentChanged() => ownerBody = null;
        void LateUpdate() => Apply();

        void Apply()
        {
            if (!farPanel) Awake();
            if (transform.parent && !ownerBody)
            {
                var body = transform.parent.Find("Body");
                if (body) ownerBody = body.GetComponent<SpriteRenderer>();
            }
            bool attached = transform.parent && ownerBody && ownerBody.enabled;
            farPanel.enabled = nearPanel.enabled = glint.enabled = attached;
            if (!attached) return;
            farPanel.sortingLayerID = nearPanel.sortingLayerID = glint.sortingLayerID = ownerBody.sortingLayerID;
            farPanel.sortingOrder = ownerBody.sortingOrder - 3;
            nearPanel.sortingOrder = ownerBody.sortingOrder + 3;
            glint.sortingOrder = ownerBody.sortingOrder + 4;
        }
    }
}


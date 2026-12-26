using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using ShapeOfDreamsDreamPact.Protection;
using UObject = UnityEngine.Object;

namespace ShapeOfDreamsDreamPact.UI
{
    /// <summary>
    /// Mounts lightweight non-raycast procedural Gold Padlock badges on locked Memories (UI_InGame_SkillButton)
    /// and locked Essences (UI_InGame_GemSlot). All created objects are tracked and destroyed on OnDestroy().
    /// </summary>
    internal sealed class EquipmentLockOverlay : IDisposable
    {
        private const string BadgeObjectName = "DreamPact_LockBadge";

        private static readonly FieldInfo GemGroupButtonField =
            AccessTools.Field(typeof(UI_InGame_SkillButton_GemGroup), "_button");
        private static readonly FieldInfo SkillButtonTypeField =
            AccessTools.Field(typeof(UI_InGame_SkillButton), "skillType");

        private readonly EquipmentLockService _locks;
        private readonly List<GameObject> _createdBadges = new List<GameObject>();

        public EquipmentLockOverlay(EquipmentLockService locks)
        {
            _locks = locks;
        }

        public void Dispose()
        {
            for (int i = _createdBadges.Count - 1; i >= 0; i--)
            {
                if (_createdBadges[i] != null) UObject.Destroy(_createdBadges[i]);
            }
            _createdBadges.Clear();
        }

        public void SyncGemGroup(UI_InGame_SkillButton_GemGroup group)
        {
            if (group == null || _locks == null) return;
            try
            {
                UI_InGame_SkillButton btn = GemGroupButtonField != null ? GemGroupButtonField.GetValue(group) as UI_InGame_SkillButton : null;
                if (btn == null) return;

                HeroSkillLocation skillLoc = ResolveSkillType(btn);
                bool skillLocked = _locks.IsSkillLocked(skillLoc);
                SyncBadge(btn.transform, skillLocked, 18f, new Vector2(-4f, -4f));

                UI_InGame_GemSlot[] slots = group.activeGemSlots;
                if (slots != null)
                {
                    for (int i = 0; i < slots.Length; i++)
                    {
                        UI_InGame_GemSlot slot = slots[i];
                        if (slot == null) continue;
                        GemLocation gLoc = slot.thisSlotLocation;
                        bool gemLocked = _locks.IsGemLocked(gLoc);
                        SyncBadge(slot.transform, gemLocked, 14f, new Vector2(-2f, -2f));
                    }
                }
            }
            catch
            {
            }
        }

        private void SyncBadge(Transform parent, bool visible, float size, Vector2 offset)
        {
            if (parent == null) return;
            Transform existing = parent.Find(BadgeObjectName);
            if (existing == null)
            {
                if (!visible) return;
                GameObject go = new GameObject(BadgeObjectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(LayoutElement));
                go.layer = parent.gameObject.layer;
                go.transform.SetParent(parent, false);
                go.GetComponent<LayoutElement>().ignoreLayout = true;

                RectTransform rt = (RectTransform)go.transform;
                rt.anchorMin = new Vector2(1f, 1f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(1f, 1f);
                rt.anchoredPosition = offset;
                rt.sizeDelta = new Vector2(size, size);

                Image img = go.GetComponent<Image>();
                img.sprite = PactUiPrimitives.PadlockSprite;
                img.color = PactTheme.Gold;
                img.raycastTarget = false;

                _createdBadges.Add(go);
                return;
            }

            if (existing.gameObject.activeSelf != visible)
            {
                existing.gameObject.SetActive(visible);
            }
        }

        private static HeroSkillLocation ResolveSkillType(UI_InGame_SkillButton btn)
        {
            if (btn != null && SkillButtonTypeField != null)
            {
                object v = SkillButtonTypeField.GetValue(btn);
                if (v is HeroSkillLocation) return (HeroSkillLocation)v;
            }
            return HeroSkillLocation.Q;
        }
    }
}

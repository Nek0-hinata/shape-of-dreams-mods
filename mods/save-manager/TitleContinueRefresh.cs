using UnityEngine;

namespace ShapeOfDreamsSaveManager
{
    internal static class TitleContinueRefresh
    {
        internal static int Refresh()
        {
            int count = 0;
            foreach (UI_Title_ContinueDreaming view in Resources.FindObjectsOfTypeAll<UI_Title_ContinueDreaming>())
            {
                if (view == null || !view.gameObject.scene.IsValid()) continue;
                // The official OnEnable validates data and updates both labels.
                // Hidden buttons are intentionally included: that is the bug this fixes.
                view.gameObject.SetActive(false);
                view.gameObject.SetActive(true);
                count++;
            }
            return count;
        }
    }
}

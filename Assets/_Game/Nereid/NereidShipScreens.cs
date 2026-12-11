using TMPro;
using UnityEngine;

namespace Raid.Nereid
{
    // Idle physical displays read the same confirmed team state as the interactive console UI.
    public sealed class NereidShipScreens : MonoBehaviour
    {
        public ShipConsole[] stations;
        public TMP_Text[] screens;
        float next;
        void Update()
        {
            if(Time.unscaledTime<next)return;
            next=Time.unscaledTime+.25f;
            for(int i=0;i<screens.Length && i<stations.Length;i++)
            {
                var station=stations[i];
                var text=screens[i];
                if (!text) continue;
                bool available=station && station.isActiveAndEnabled && station.kind==ShipConsoleKind.SkillTree;
                if (text.gameObject.activeSelf!=available) text.gameObject.SetActive(available);
                if (available && text.text!="УЛУЧШЕНИЯ") text.SetText("УЛУЧШЕНИЯ");
            }
        }
    }
}

using UnityEngine;
namespace Raid.UI
{
    [System.Serializable]
    public sealed class UiPalette
    {
        public Color steel = UiTheme.Hex("081416");
        public Color panel = UiTheme.Hex("152527");
        public Color edge = UiTheme.Hex("63736F");
        public Color text = UiTheme.Hex("E5E9E5");
        public Color muted = UiTheme.Hex("A4B5AF");
        public Color cyan = UiTheme.Hex("A5E8DB");
        public Color green = UiTheme.Hex("C2DFCA");
        public Color amber = UiTheme.Hex("D4AA79");
        public Color red = UiTheme.Hex("C97171");
    }

    public static class UiTheme
    {
        static readonly UiPalette Defaults = new UiPalette();
        static UiPalette Palette => UiRoot.Instance && UiRoot.Instance.palette != null ? UiRoot.Instance.palette : Defaults;
        public static Color Steel => Palette.steel;
        public static Color Panel => Palette.panel;
        public static Color Edge => Palette.edge;
        public static Color Text => Palette.text;
        public static Color Muted => Palette.muted;
        public static Color Cyan => Palette.cyan;
        public static Color Green => Palette.green;
        public static Color Amber => Palette.amber;
        public static Color Red => Palette.red;
        internal static Color Hex(string value) { Color c; ColorUtility.TryParseHtmlString("#"+value,out c); return c; }
    }
    // Local presentation state only. The server continues validating every action.
    public static class UiInputGate
    {
        public static bool Active, Modal, AllowAssist, PointerReserved, MonitorLook;
        public static float ResumeAt;
        public static bool Blocked => Active && (Modal || Time.unscaledTime < ResumeAt || !Application.isFocused);
        public static void Reset() { Active=false; Modal=false; AllowAssist=false; PointerReserved=false; MonitorLook=false; ResumeAt=0; }
    }
    public enum UiPage { None, Main, Connection, Crew, Terminal, Cargo, Pause, Settings, SkillTree, CreateSession, JoinSession }
    public interface IUiController
    {
        UiContext Context { get; }
        UiSettings Settings { get; }
        bool CommandPending { get; }
        void Send(WorldAction action, long id=0);
        void AssignFish(CatchDestination source, CatchDestination destination, long[] ids);
        void Confirm(string title, string description, System.Action confirmed, MaterialCost? materials=null);
        void ShowPage(UiPage page);
        void ClosePanel();
        void Toast(string message, bool dangerous=false);
        void ApplySettings();
    }
    [System.Serializable]
    public sealed class UiSettings
    {
        public float scale=1f, fov=80f, sensitivity=1f, fishingCamera=1f;
        public float cameraShake=1f, hitImpulse=1f;
        public bool reduceInterfaceMotion;
        public float masterVolume=1f, musicVolume=1f, effectsVolume=1f, uiVolume=1f;
        public int resolutionWidth, resolutionHeight, displayMode=1;
        public bool vsync=true;
        public int quality=2;
        public UiSettings Copy() => (UiSettings)MemberwiseClone();
        public bool SameVideo(UiSettings other) => displayMode==other.displayMode &&
            resolutionWidth==other.resolutionWidth && resolutionHeight==other.resolutionHeight;
        public bool Same(UiSettings other) => SameVideo(other) && quality==other.quality && vsync==other.vsync &&
            scale==other.scale && fov==other.fov && sensitivity==other.sensitivity && fishingCamera==other.fishingCamera &&
            cameraShake==other.cameraShake && hitImpulse==other.hitImpulse && reduceInterfaceMotion==other.reduceInterfaceMotion &&
            masterVolume==other.masterVolume && musicVolume==other.musicVolume && effectsVolume==other.effectsVolume && uiVolume==other.uiVolume;

        public static UiSettings Load() => new UiSettings {
            scale=Mathf.Clamp(PlayerPrefs.GetFloat("RAID011.scale",1f),.9f,1.2f),
            fishingCamera=Mathf.Clamp01(PlayerPrefs.GetFloat("RAID014.fishingCamera",1f)),
            cameraShake=Mathf.Clamp01(PlayerPrefs.GetFloat("RAID018.cameraShake",1f)),
            hitImpulse=Mathf.Clamp01(PlayerPrefs.GetFloat("RAID018.hitImpulse",1f)),
            reduceInterfaceMotion=PlayerPrefs.GetInt("RAID019.skillMotion",0)!=0,
            fov=Mathf.Clamp(PlayerPrefs.GetFloat("RAID011.fov",80f),65f,100f),
            sensitivity=Mathf.Clamp(PlayerPrefs.GetFloat("RAID011.sensitivity",1f),.4f,2f),
            masterVolume=Mathf.Clamp01(PlayerPrefs.GetFloat("RAIDUI.masterVolume",1f)),
            musicVolume=Mathf.Clamp01(PlayerPrefs.GetFloat("RAIDUI.musicVolume",1f)),
            effectsVolume=Mathf.Clamp01(PlayerPrefs.GetFloat("RAIDUI.effectsVolume",1f)),
            uiVolume=Mathf.Clamp01(PlayerPrefs.GetFloat("RAIDUI.uiVolume",1f)),
            resolutionWidth=PlayerPrefs.GetInt("RAIDUI.resolutionWidth",Screen.width),
            resolutionHeight=PlayerPrefs.GetInt("RAIDUI.resolutionHeight",Screen.height),
            displayMode=PlayerPrefs.GetInt("RAIDUI.displayMode",SettingsDisplay.ModeIndex),
            quality=Mathf.Clamp(PlayerPrefs.GetInt("RAIDUI.quality",2),0,2),
            vsync=PlayerPrefs.GetInt("RAIDUI.vsync",1)!=0
        };

        public void Reset()
        {
            scale=1;fov=80;sensitivity=1;fishingCamera=1;cameraShake=1;hitImpulse=1;reduceInterfaceMotion=false;
            masterVolume=musicVolume=effectsVolume=uiVolume=1;
            resolutionWidth=SettingsDisplay.Desktop.x;resolutionHeight=SettingsDisplay.Desktop.y;displayMode=1;vsync=true;quality=2;
        }

        public void Save()
        {
            PlayerPrefs.SetFloat("RAID014.fishingCamera",fishingCamera);
            PlayerPrefs.SetFloat("RAID018.cameraShake",cameraShake);PlayerPrefs.SetFloat("RAID018.hitImpulse",hitImpulse);
            PlayerPrefs.SetInt("RAID019.skillMotion",reduceInterfaceMotion?1:0);
            PlayerPrefs.SetFloat("RAID011.scale",scale);
            PlayerPrefs.SetFloat("RAID011.fov",fov); PlayerPrefs.SetFloat("RAID011.sensitivity",sensitivity);
            PlayerPrefs.SetFloat("RAIDUI.masterVolume",masterVolume);PlayerPrefs.SetFloat("RAIDUI.musicVolume",musicVolume);
            PlayerPrefs.SetFloat("RAIDUI.effectsVolume",effectsVolume);PlayerPrefs.SetFloat("RAIDUI.uiVolume",uiVolume);
            PlayerPrefs.SetInt("RAIDUI.resolutionWidth",resolutionWidth);PlayerPrefs.SetInt("RAIDUI.resolutionHeight",resolutionHeight);
            PlayerPrefs.SetInt("RAIDUI.displayMode",displayMode);PlayerPrefs.SetInt("RAIDUI.vsync",vsync?1:0);
            PlayerPrefs.SetInt("RAIDUI.quality",quality);
            PlayerPrefs.SetInt("RAIDUI.displayConfigured",1);
            PlayerPrefs.Save();
        }
    }
}

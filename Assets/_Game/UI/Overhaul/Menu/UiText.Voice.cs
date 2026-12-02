namespace Raid.UI
{
    // Match the shipped Russian interface. All voice copy lives alongside the menu strings.
    public static partial class UiText
    {
        public const string VoiceSection = "ГОЛОСОВОЙ ЧАТ";
        public const string ChatEnabled = "Голосовой чат";
        public const string MicMode = "Режим микрофона";
        public static readonly string[] MicModes = { "По клавише", "Открытый", "Отключён" };
        public const string TalkKey = "Клавиша разговора";
        public const string PressTalkKey = "Нажмите клавишу…";
        public static string KeyConflict(string path,string action) =>
            UnityEngine.InputSystem.InputControlPath.ToHumanReadableString(path,
                UnityEngine.InputSystem.InputControlPath.HumanReadableStringOptions.OmitDevice) +
            " уже используется — " + action + ". Выберите другую клавишу.";
        public const string VoiceVolume = "Громкость голосов";
        public const string DeviceNote = "Микрофон выбирается в настройках Steam";
        public const string VoiceOffline = "Для проверки подключите Steam";
        public const string MicUnavailable = "Микрофон недоступен. Проверьте устройство в Steam";
        public const string MicTest = "Проверка микрофона";
        public const string StartMicTest = "Начать";
        public const string StopMicTest = "Завершить";
        public const string SignalLevel = "Уровень сигнала";
        public const string CrewVoices = "ГОЛОСА НАПАРНИКОВ";
        public const string NoPeers = "Других участников пока нет";
        public const string PeerSilent = "Заглушён";
        public const string PeerSound = "Со звуком";
        public const string Speaking = "Говорит";
        public const string MicOff = "МИКР. ВЫКЛ";
        public const string MicLive = "●  МИКРОФОН";
        public const string MicReady = "МИКР. ОЖИДАЕТ";
        public const string MicTesting = "ТЕСТ МИКР.";
        public static string MicStatus(bool muted, bool online, bool error, bool testing, bool recording)
        {
            if (muted) return MicOff;
            if (!online) return "ГОЛОС НЕДОСТУПЕН";
            if (error) return "МИКР. НЕДОСТУПЕН";
            if (testing) return MicTesting;
            return recording ? MicLive : MicReady;
        }
    }
}

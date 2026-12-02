namespace PreySense.Frontend.Services;

internal static partial class UiText
{
    private static void AddBatteryText()
    {
        (string Key, string Chinese, string Hindi, string Spanish, string French, string Turkish)[] rows =
        [
            ("Battery", "电池", "बैटरी", "Batería", "Batterie", "Pil"),
            ("Charging", "正在充电", "चार्ज हो रही है", "Cargando", "En charge", "Şarj oluyor"),
            ("Discharging", "正在放电", "डिस्चार्ज हो रही है", "Descargando", "En décharge", "Deşarj oluyor"),
            ("Discharging on AC", "交流电源下放电", "AC पर डिस्चार्ज", "Descargando con CA", "Décharge sur secteur", "AC'de deşarj oluyor"),
            ("Idle", "空闲", "निष्क्रिय", "Inactiva", "Inactive", "Boşta"),
            ("Unavailable", "不可用", "अनुपलब्ध", "No disponible", "Indisponible", "Kullanılamıyor"),
            ("AC", "交流电源", "AC", "CA", "Secteur", "AC"),
        ];
        foreach (var row in rows)
        {
            Chinese[row.Key] = row.Chinese;
            Hindi[row.Key] = row.Hindi;
            Spanish[row.Key] = row.Spanish;
            French[row.Key] = row.French;
            Turkish[row.Key] = row.Turkish;
        }
    }
}

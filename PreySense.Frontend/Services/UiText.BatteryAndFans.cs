namespace PreySense.Frontend.Services;

internal static partial class UiText
{
    private static void AddBatteryAndFanCurveText()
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
            ("Curve Interpolation", "曲线插值", "वक्र इंटरपोलेशन", "Interpolación de curva", "Interpolation de courbe", "Eğri İnterpolasyonu"),
            ("Stepped", "阶梯", "चरणबद्ध", "Escalonada", "Par paliers", "Kademeli"),
            ("Linear", "线性", "रेखीय", "Lineal", "Linéaire", "Doğrusal"),
            ("Temperature Hysteresis", "温度滞后", "तापमान हिस्टैरिसीस", "Histéresis de temperatura", "Hystérésis de température", "Sıcaklık Histerezisi"),
            ("Fan Speed Decrease Delay", "降速延迟", "पंखे की गति घटने में देरी", "Retardo de reducción de ventilador", "Délai de baisse des ventilateurs", "Fan Hızı Düşüş Gecikmesi"),
            ("How far the temperature must fall before the fans slow down.", "温度需下降多少，风扇才会降速。", "पंखे धीमे होने से पहले तापमान को कितना गिरना चाहिए।", "Cuánto debe bajar la temperatura antes de que los ventiladores se frenen.", "De combien la température doit baisser avant que les ventilateurs ralentissent.", "Fanlar yavaşlamadan önce sıcaklığın ne kadar düşmesi gerektiği."),
            ("How long a lower fan speed must hold before it is applied.", "较低的风扇转速需持续多久才会应用。", "कम पंखा गति लागू होने से पहले कितनी देर बनी रहनी चाहिए।", "Cuánto tiempo debe mantenerse una velocidad menor antes de aplicarla.", "Durée pendant laquelle une vitesse plus basse doit se maintenir avant d’être appliquée.", "Daha düşük fan hızının uygulanmadan önce ne kadar sürmesi gerektiği."),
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

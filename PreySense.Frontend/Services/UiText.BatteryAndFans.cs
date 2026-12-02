namespace PreySense.Frontend.Services;

internal static partial class UiText
{
    private static void AddBatteryAndFanCurveText()
    {
        (string Key, string Chinese, string Hindi, string Spanish, string French, string Turkish)[] rows =
        [
            ("Battery", "电池", "बैटरी", "Batería", "Batterie", "Pil"),
            ("Charging", "正在充电", "चार्ज हो रही है", "Cargando", "En charge", "Şarj oluyor"),
            ("On battery", "使用电池", "बैटरी पर", "Con batería", "Sur batterie", "Pilde"),
            ("Discharging on AC", "交流电源下放电", "AC पर डिस्चार्ज", "Descargando con CA", "Décharge sur secteur", "AC'de deşarj oluyor"),
            ("Plugged in", "已接通电源", "प्लग इन", "Enchufado", "Branché", "Prize takılı"),
            ("Unavailable", "不可用", "अनुपलब्ध", "No disponible", "Indisponible", "Kullanılamıyor"),
            ("{0} Temp", "{0} 温度", "{0} तापमान", "Temperatura de {0}", "Température {0}", "{0} Sıcaklığı"),
            ("Below First Point", "第一个点以下", "पहले बिंदु से नीचे", "Por debajo del primer punto", "Sous le premier point", "İlk noktanın altında"),
            ("Double-click the graph to add a point", "双击图表添加点", "बिंदु जोड़ने के लिए ग्राफ़ पर डबल-क्लिक करें", "Doble clic en el gráfico para añadir un punto", "Double-cliquez sur le graphique pour ajouter un point", "Nokta eklemek için grafiğe çift tıklayın"),
            ("Up to 12 points per fan", "每个风扇最多 12 个点", "प्रति पंखा अधिकतम 12 बिंदु", "Hasta 12 puntos por ventilador", "Jusqu’à 12 points par ventilateur", "Fan başına en fazla 12 nokta"),
            ("Remove Point", "删除点", "बिंदु हटाएँ", "Quitar punto", "Supprimer le point", "Noktayı Kaldır"),
            ("Copy to GPU Fan", "复制到 GPU 风扇", "GPU पंखे में कॉपी करें", "Copiar al ventilador GPU", "Copier vers le ventilateur GPU", "GPU Fanına Kopyala"),
            ("Copy to CPU Fan", "复制到 CPU 风扇", "CPU पंखे में कॉपी करें", "Copiar al ventilador CPU", "Copier vers le ventilateur CPU", "CPU Fanına Kopyala"),
            ("Minimum RPM", "最低 RPM", "न्यूनतम RPM", "RPM mínimas", "RPM minimum", "Minimum RPM"),
            ("The fan runs at least this fast. The firmware adds the request on top of its own speed for the current temperature, so it can run faster.",
             "风扇至少以此转速运行。固件会在其当前温度对应的转速之上叠加该请求，因此实际可能更快。",
             "पंखा कम से कम इतनी गति से चलेगा। फ़र्मवेयर इस अनुरोध को मौजूदा तापमान के लिए अपनी गति के ऊपर जोड़ता है, इसलिए यह तेज़ चल सकता है।",
             "El ventilador gira al menos a esta velocidad. El firmware suma la petición a su propia velocidad para la temperatura actual, así que puede ir más rápido.",
             "Le ventilateur tourne au moins à cette vitesse. Le firmware ajoute la demande à sa propre vitesse pour la température actuelle ; il peut donc tourner plus vite.",
             "Fan en az bu hızda döner. Ürün yazılımı isteği mevcut sıcaklık için kendi hızının üzerine ekler, bu yüzden daha hızlı dönebilir."),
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

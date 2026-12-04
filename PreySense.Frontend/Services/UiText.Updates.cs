namespace PreySense.Frontend.Services;

internal static partial class UiText
{
    private static void AddUpdateText()
    {
        (string Key, string Chinese, string Hindi, string Spanish, string French, string Turkish)[] rows =
        [
            ("Updates", "更新", "अपडेट", "Actualizaciones", "Mises à jour", "Güncellemeler"),
            ("Check for Updates", "检查更新", "अपडेट जाँचें", "Buscar actualizaciones", "Rechercher des mises à jour", "Güncellemeleri Denetle"),
            ("Check for Updates at Startup", "启动时检查更新", "शुरू होने पर अपडेट जाँचें", "Buscar actualizaciones al iniciar", "Rechercher les mises à jour au démarrage", "Başlangıçta Güncellemeleri Denetle"),
            ("Check", "检查", "जाँचें", "Buscar", "Rechercher", "Denetle"),
            ("Notifications", "通知", "सूचनाएँ", "Notificaciones", "Notifications", "Bildirimler"),
            ("Windows Power Mode", "Windows 电源模式", "Windows पावर मोड", "Modo de energía de Windows", "Mode d'alimentation Windows", "Windows Güç Modu"),
            ("Best power efficiency", "最佳能效", "सर्वोत्तम ऊर्जा दक्षता", "Mejor eficiencia energética", "Meilleure efficacité énergétique", "En İyi Güç Verimliliği"),
            ("Best performance", "最佳性能", "सर्वोत्तम प्रदर्शन", "Mejor rendimiento", "Meilleures performances", "En İyi Performans"),
            ("Don't change", "不更改", "न बदलें", "No cambiar", "Ne pas modifier", "Değiştirme"),
            ("On-Screen Display", "屏幕显示", "ऑन-स्क्रीन डिस्प्ले", "Aviso en pantalla", "Affichage à l'écran", "Ekran Göstergesi"),
            ("CPU Temperature Icon", "CPU 温度图标", "CPU तापमान आइकन", "Icono de temperatura de CPU", "Icône de température CPU", "CPU Sıcaklık Simgesi"),
            ("GPU Temperature Icon", "GPU 温度图标", "GPU तापमान आइकन", "Icono de temperatura de GPU", "Icône de température GPU", "GPU Sıcaklık Simgesi"),
            ("Update now", "立即更新", "अभी अपडेट करें", "Actualizar ahora", "Mettre à jour", "Şimdi Güncelle"),
            ("Not now", "以后再说", "अभी नहीं", "Ahora no", "Plus tard", "Şimdi Değil"),
            ("Skip this version", "跳过此版本", "यह संस्करण छोड़ें", "Omitir esta versión", "Ignorer cette version", "Bu Sürümü Atla"),
            ("PreySense {0} is the latest version.", "PreySense {0} 已是最新版本。", "PreySense {0} नवीनतम संस्करण है।", "PreySense {0} es la última versión.", "PreySense {0} est la dernière version.", "PreySense {0} en son sürüm."),
            ("Could not check for updates.", "无法检查更新。", "अपडेट जाँच नहीं हो सकी।", "No se pudo buscar actualizaciones.", "Impossible de rechercher les mises à jour.", "Güncellemeler denetlenemedi."),
            ("PreySense will download the update, restart and keep your settings.", "PreySense 将下载更新并重新启动，您的设置会保留。", "PreySense अपडेट डाउनलोड करके फिर से शुरू होगा और आपकी सेटिंग्स बनी रहेंगी।", "PreySense descargará la actualización y se reiniciará conservando tu configuración.", "PreySense téléchargera la mise à jour et redémarrera en conservant vos réglages.", "PreySense güncellemeyi indirip yeniden başlayacak, ayarlarınız korunacak."),
            ("Refresh Rate", "刷新率", "रिफ्रेश रेट", "Tasa de refresco", "Taux de rafraîchissement", "Yenileme Hızı"),
            ("MUX (restart)", "MUX（需重启）", "MUX (रीस्टार्ट)", "MUX (reinicia)", "MUX (redémarrage)", "MUX (yeniden başlatır)"),
            ("The update could not be installed.", "无法安装更新。", "अपडेट इंस्टॉल नहीं हो सका।", "No se pudo instalar la actualización.", "Impossible d’installer la mise à jour.", "Güncelleme yüklenemedi."),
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

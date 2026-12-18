namespace CrgMonitor.Core;

/// <summary>Languages of the menu in the order in which it offers them.</summary>
public enum Language
{
    English, Slovak, Czech, Polish, Hungarian, German, Ukrainian,
    Spanish, French, Italian, Portuguese, Russian, Chinese, Japanese,
}

/// <summary>All texts of the menu in one language. A missing translation does not compile.</summary>
public sealed record MenuTexts(
    string Show, string Number, string Graph, string NumberAndGraph, string MoveLeft, string MoveRight,
    string AddTemperature, string Rename, string Remove, string RedFrom, string Motherboard, string NameLabel, string Cancel,
    string Temperatures,
    string Look, string LookLine, string LookBig, string LookOverlay, string LookVertical, string LookColumns,
    string GraphType, string AreaLine, string Area, string Line, string Bars, string Blocks,
    string Colors, string Aurora, string Original, string Neon, string Sunset, string Ice,
    string Width, string Narrow, string NormalWidth, string Wide,
    string Refresh, string Autostart, string LanguageMenu, string Exit,
    string CheckForUpdates, string UpdateTo, string UpdateFailed,
    string Support, string PcDetails, string Copy, string Close)
{
    public static string OwnName(Language language) => language switch
    {
        Language.Slovak => "Slovenčina",
        Language.Czech => "Čeština",
        Language.Polish => "Polski",
        Language.Hungarian => "Magyar",
        Language.German => "Deutsch",
        Language.Ukrainian => "Українська",
        Language.Spanish => "Español",
        Language.French => "Français",
        Language.Italian => "Italiano",
        Language.Portuguese => "Português (Brasil)",
        Language.Russian => "Русский",
        Language.Chinese => "简体中文",
        Language.Japanese => "日本語",
        _ => "English",
    };

    public string Name(StripStyle style) => style switch
    {
        StripStyle.Big => LookBig,
        StripStyle.Overlay => LookOverlay,
        StripStyle.Vertical => LookVertical,
        StripStyle.Columns => LookColumns,
        _ => LookLine,
    };

    public string Name(GraphStyle graph) => graph switch
    {
        GraphStyle.Area => Area,
        GraphStyle.Line => Line,
        GraphStyle.Bars => Bars,
        GraphStyle.Blocks => Blocks,
        _ => AreaLine,
    };

    public string Name(StripWidth width) => width switch
    {
        StripWidth.Narrow => Narrow,
        StripWidth.Wide => Wide,
        _ => NormalWidth,
    };

    public string Name(ColorTheme theme) => theme switch
    {
        ColorTheme.Original => Original,
        ColorTheme.Neon => Neon,
        ColorTheme.Sunset => Sunset,
        ColorTheme.Ice => Ice,
        _ => Aurora,
    };

    public static MenuTexts For(Language language) => language switch
    {
        Language.Slovak => new(
            "Zobraziť", "Číslo", "Graf", "Číslo aj graf", "Posunúť doľava", "Posunúť doprava",
            "Pridať teplotu", "Premenovať…", "Odstrániť", "Červená od", "Doska", "Názov", "Zrušiť",
            "Teploty",
            "Vzhľad", "Text nad grafom", "Veľké percentá", "Text na grafe", "Názov zvislo", "Iba čísla",
            "Typ grafu", "Plocha s čiarou", "Plocha", "Čiara", "Stĺpce", "Kocky",
            "Farby", "Polárna žiara", "Pôvodné", "Neón", "Západ slnka", "Ľad",
            "Šírka", "Úzka", "Normálna", "Široká",
            "Obnovovanie", "Spúšťať s Windows", "Jazyk (Language)", "Ukončiť",
            "Kontrolovať aktualizácie", "Aktualizovať na {0}", "Aktualizáciu sa nepodarilo stiahnuť. Skúste to neskôr.",
            "Podporiť CRG Monitor",
            "Údaje o počítači", "Kopírovať", "Zavrieť"),
        Language.Czech => new(
            "Zobrazit", "Číslo", "Graf", "Číslo i graf", "Posunout doleva", "Posunout doprava",
            "Přidat teplotu", "Přejmenovat…", "Odebrat", "Červená od", "Deska", "Název", "Zrušit",
            "Teploty",
            "Vzhled", "Text nad grafem", "Velká procenta", "Text na grafu", "Název svisle", "Pouze čísla",
            "Typ grafu", "Plocha s čárou", "Plocha", "Čára", "Sloupce", "Kostky",
            "Barvy", "Polární záře", "Původní", "Neon", "Západ slunce", "Led",
            "Šířka", "Úzká", "Normální", "Široká",
            "Obnovování", "Spouštět s Windows", "Jazyk (Language)", "Ukončit",
            "Kontrolovat aktualizace", "Aktualizovat na {0}", "Aktualizaci se nepodařilo stáhnout. Zkuste to později.",
            "Podpořit CRG Monitor",
            "Údaje o počítači", "Kopírovat", "Zavřít"),
        Language.Polish => new(
            "Pokaż", "Liczba", "Wykres", "Liczba i wykres", "Przesuń w lewo", "Przesuń w prawo",
            "Dodaj temperaturę", "Zmień nazwę…", "Usuń", "Czerwona od", "Płyta główna", "Nazwa", "Anuluj",
            "Temperatury",
            "Wygląd", "Tekst nad wykresem", "Duże procenty", "Tekst na wykresie", "Nazwa pionowo", "Tylko liczby",
            "Typ wykresu", "Obszar z linią", "Obszar", "Linia", "Słupki", "Klocki",
            "Kolory", "Zorza polarna", "Oryginalne", "Neon", "Zachód słońca", "Lód",
            "Szerokość", "Wąska", "Normalna", "Szeroka",
            "Odświeżanie", "Uruchamiaj z Windows", "Język (Language)", "Zakończ",
            "Sprawdzaj aktualizacje", "Zaktualizuj do {0}", "Nie udało się pobrać aktualizacji. Spróbuj ponownie później.",
            "Wesprzyj CRG Monitor",
            "Informacje o komputerze", "Kopiuj", "Zamknij"),
        Language.Hungarian => new(
            "Megjelenítés", "Szám", "Grafikon", "Szám és grafikon", "Mozgatás balra", "Mozgatás jobbra",
            "Hőmérséklet hozzáadása", "Átnevezés…", "Eltávolítás", "Piros ettől", "Alaplap", "Név", "Mégse",
            "Hőmérsékletek",
            "Megjelenés", "Szöveg a grafikon felett", "Nagy százalékok", "Szöveg a grafikonon", "Függőleges név", "Csak számok",
            "Grafikon típusa", "Terület vonallal", "Terület", "Vonal", "Oszlopok", "Kockák",
            "Színek", "Sarki fény", "Eredeti", "Neon", "Naplemente", "Jég",
            "Szélesség", "Keskeny", "Normál", "Széles",
            "Frissítés", "Indítás a Windowszal", "Nyelv (Language)", "Kilépés",
            "Frissítések keresése", "Frissítés erre: {0}", "A frissítést nem sikerült letölteni. Próbálja meg később.",
            "CRG Monitor támogatása",
            "A számítógép adatai", "Másolás", "Bezárás"),
        Language.German => new(
            "Anzeigen", "Zahl", "Diagramm", "Zahl und Diagramm", "Nach links", "Nach rechts",
            "Temperatur hinzufügen", "Umbenennen…", "Entfernen", "Rot ab", "Mainboard", "Name", "Abbrechen",
            "Temperaturen",
            "Darstellung", "Text über dem Diagramm", "Große Prozentwerte", "Text im Diagramm", "Name senkrecht", "Nur Zahlen",
            "Diagrammtyp", "Fläche mit Linie", "Fläche", "Linie", "Säulen", "Blöcke",
            "Farben", "Polarlicht", "Original", "Neon", "Sonnenuntergang", "Eis",
            "Breite", "Schmal", "Normal", "Breit",
            "Aktualisierung", "Mit Windows starten", "Sprache (Language)", "Beenden",
            "Nach Updates suchen", "Auf {0} aktualisieren", "Das Update konnte nicht heruntergeladen werden. Bitte versuchen Sie es später erneut.",
            "CRG Monitor unterstützen",
            "Infos zum PC", "Kopieren", "Schließen"),
        Language.Ukrainian => new(
            "Показувати", "Число", "Графік", "Число й графік", "Перемістити ліворуч", "Перемістити праворуч",
            "Додати температуру", "Перейменувати…", "Вилучити", "Червона від", "Материнська плата", "Назва", "Скасувати",
            "Температури",
            "Вигляд", "Текст над графіком", "Великі відсотки", "Текст на графіку", "Назва вертикально", "Лише числа",
            "Тип графіка", "Область із лінією", "Область", "Лінія", "Стовпці", "Блоки",
            "Кольори", "Полярне сяйво", "Початкові", "Неон", "Захід сонця", "Лід",
            "Ширина", "Вузька", "Звичайна", "Широка",
            "Оновлення", "Запускати з Windows", "Мова (Language)", "Вийти",
            "Перевіряти оновлення", "Оновити до {0}", "Не вдалося завантажити оновлення. Спробуйте пізніше.",
            "Підтримати CRG Monitor",
            "Відомості про комп’ютер", "Копіювати", "Закрити"),
        Language.Spanish => new(
            "Mostrar", "Número", "Gráfico", "Número y gráfico", "Mover a la izquierda", "Mover a la derecha",
            "Añadir temperatura", "Cambiar nombre…", "Quitar", "Rojo desde", "Placa base", "Nombre", "Cancelar",
            "Temperaturas",
            "Aspecto", "Texto encima del gráfico", "Porcentajes grandes", "Texto dentro del gráfico", "Nombre vertical", "Solo números",
            "Tipo de gráfico", "Área con línea", "Área", "Línea", "Barras", "Bloques",
            "Colores", "Aurora boreal", "Original", "Neón", "Atardecer", "Hielo",
            "Anchura", "Estrecha", "Normal", "Ancha",
            "Actualización", "Iniciar con Windows", "Idioma (Language)", "Salir",
            "Buscar actualizaciones", "Actualizar a {0}", "No se pudo descargar la actualización. Inténtelo más tarde.",
            "Apoyar CRG Monitor",
            "Datos del equipo", "Copiar", "Cerrar"),
        Language.French => new(
            "Afficher", "Nombre", "Graphique", "Nombre et graphique", "Déplacer à gauche", "Déplacer à droite",
            "Ajouter une température", "Renommer…", "Supprimer", "Rouge à partir de", "Carte mère", "Nom", "Annuler",
            "Températures",
            "Apparence", "Texte au-dessus du graphique", "Grands pourcentages", "Texte dans le graphique", "Nom vertical", "Nombres seuls",
            "Type de graphique", "Aire avec ligne", "Aire", "Ligne", "Barres", "Blocs",
            "Couleurs", "Aurore boréale", "Origine", "Néon", "Coucher de soleil", "Glace",
            "Largeur", "Étroite", "Normale", "Large",
            "Actualisation", "Démarrer avec Windows", "Langue (Language)", "Quitter",
            "Rechercher les mises à jour", "Mettre à jour vers {0}", "Impossible de télécharger la mise à jour. Réessayez plus tard.",
            "Soutenir CRG Monitor",
            "Informations sur le PC", "Copier", "Fermer"),
        Language.Italian => new(
            "Mostra", "Numero", "Grafico", "Numero e grafico", "Sposta a sinistra", "Sposta a destra",
            "Aggiungi temperatura", "Rinomina…", "Rimuovi", "Rosso da", "Scheda madre", "Nome", "Annulla",
            "Temperature",
            "Aspetto", "Testo sopra il grafico", "Percentuali grandi", "Testo nel grafico", "Nome verticale", "Solo numeri",
            "Tipo di grafico", "Area con linea", "Area", "Linea", "Barre", "Blocchi",
            "Colori", "Aurora boreale", "Originali", "Neon", "Tramonto", "Ghiaccio",
            "Larghezza", "Stretta", "Normale", "Larga",
            "Aggiornamento", "Avvia con Windows", "Lingua (Language)", "Esci",
            "Cerca aggiornamenti", "Aggiorna a {0}", "Impossibile scaricare l'aggiornamento. Riprova più tardi.",
            "Sostieni CRG Monitor",
            "Informazioni sul PC", "Copia", "Chiudi"),
        Language.Portuguese => new(
            "Mostrar", "Número", "Gráfico", "Número e gráfico", "Mover para a esquerda", "Mover para a direita",
            "Adicionar temperatura", "Renomear…", "Remover", "Vermelho a partir de", "Placa-mãe", "Nome", "Cancelar",
            "Temperaturas",
            "Aparência", "Texto acima do gráfico", "Porcentagens grandes", "Texto no gráfico", "Nome na vertical", "Somente números",
            "Tipo de gráfico", "Área com linha", "Área", "Linha", "Barras", "Blocos",
            "Cores", "Aurora boreal", "Originais", "Neon", "Pôr do sol", "Gelo",
            "Largura", "Estreita", "Normal", "Larga",
            "Atualização", "Iniciar com o Windows", "Idioma (Language)", "Sair",
            "Verificar atualizações", "Atualizar para {0}", "Não foi possível baixar a atualização. Tente novamente mais tarde.",
            "Apoiar o CRG Monitor",
            "Dados do computador", "Copiar", "Fechar"),
        Language.Russian => new(
            "Показывать", "Число", "График", "Число и график", "Переместить влево", "Переместить вправо",
            "Добавить температуру", "Переименовать…", "Убрать", "Красная от", "Материнская плата", "Название", "Отмена",
            "Температуры",
            "Вид", "Текст над графиком", "Крупные проценты", "Текст на графике", "Название вертикально", "Только числа",
            "Тип графика", "Область с линией", "Область", "Линия", "Столбцы", "Блоки",
            "Цвета", "Полярное сияние", "Исходные", "Неон", "Закат", "Лёд",
            "Ширина", "Узкая", "Обычная", "Широкая",
            "Обновление", "Запускать с Windows", "Язык (Language)", "Выход",
            "Проверять обновления", "Обновить до {0}", "Не удалось скачать обновление. Попробуйте позже.",
            "Поддержать CRG Monitor",
            "Сведения о компьютере", "Копировать", "Закрыть"),
        Language.Chinese => new(
            "显示", "数字", "图表", "数字和图表", "向左移动", "向右移动",
            "添加温度", "重命名…", "移除", "变红温度", "主板", "名称", "取消",
            "温度",
            "外观", "文字在图表上方", "大号百分比", "文字叠加在图表上", "竖排名称", "仅数字",
            "图表类型", "带线面积图", "面积图", "折线图", "柱状图", "方块",
            "颜色", "极光", "原始", "霓虹", "日落", "冰",
            "宽度", "窄", "标准", "宽",
            "刷新间隔", "随 Windows 启动", "语言 (Language)", "退出",
            "检查更新", "更新到 {0}", "无法下载更新。请稍后重试。",
            "支持 CRG Monitor",
            "电脑信息", "复制", "关闭"),
        Language.Japanese => new(
            "表示", "数値", "グラフ", "数値とグラフ", "左へ移動", "右へ移動",
            "温度を追加", "名前を変更…", "削除", "赤になる温度", "マザーボード", "名前", "キャンセル",
            "温度",
            "外観", "グラフの上側に文字", "大きなパーセント", "グラフに文字を重ねる", "名前を縦向き", "数値のみ",
            "グラフの種類", "線付きエリア", "エリア", "折れ線", "棒", "ブロック",
            "配色", "オーロラ", "オリジナル", "ネオン", "夕焼け", "氷",
            "幅", "狭い", "標準", "広い",
            "更新間隔", "Windows と同時に起動", "言語 (Language)", "終了",
            "更新を確認する", "{0} に更新", "更新をダウンロードできませんでした。後でもう一度お試しください。",
            "CRG Monitor を応援する",
            "PC の情報", "コピー", "閉じる"),
        _ => new(
            "Show", "Number", "Graph", "Number and graph", "Move left", "Move right",
            "Add temperature", "Rename…", "Remove", "Red from", "Motherboard", "Name", "Cancel",
            "Temperatures",
            "Look", "Text above the graph", "Large percentages", "Text over the graph", "Vertical name", "Numbers only",
            "Graph type", "Area with line", "Area", "Line", "Bars", "Blocks",
            "Colors", "Aurora", "Original", "Neon", "Sunset", "Ice",
            "Width", "Narrow", "Normal", "Wide",
            "Refresh interval", "Start with Windows", "Language", "Exit",
            "Check for updates", "Update to {0}", "The update could not be downloaded. Please try again later.",
            "Support CRG Monitor",
            "About this PC", "Copy", "Close"),
    };
}

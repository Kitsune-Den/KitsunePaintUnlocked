"""Writes Config/Localization.csv (game V3.x) and Config/Localization.txt (game V2.6).

The two files are identical. V3.x reads only the .csv and V2.6 only the .txt, and
one PaintUnlocked folder has to serve both. Edit the texts here, then run:

    python tools/loc/build-localization.py
"""
import csv
import io
import os

COLUMNS = ["english", "german", "spanish", "french", "italian", "japanese", "koreana",
           "polish", "brazilian", "russian", "turkish", "schinese", "tchinese"]

# {0} is replaced with the path of each copy to delete, one per line.
TEXTS = {
    "puWrongOcbTitle": {
        "english": "Paint Unlocked: wrong OcbCustomTextures",
        "german": "Paint Unlocked: falsches OcbCustomTextures",
        "spanish": "Paint Unlocked: OcbCustomTextures incorrecto",
        "french": "Paint Unlocked : mauvais OcbCustomTextures",
        "italian": "Paint Unlocked: OcbCustomTextures sbagliato",
        "japanese": "Paint Unlocked: OcbCustomTexturesのバージョンが違います",
        "koreana": "Paint Unlocked: 잘못된 OcbCustomTextures",
        "polish": "Paint Unlocked: niewłaściwy OcbCustomTextures",
        "brazilian": "Paint Unlocked: OcbCustomTextures errado",
        "russian": "Paint Unlocked: не тот OcbCustomTextures",
        "turkish": "Paint Unlocked: yanlış OcbCustomTextures",
        "schinese": "Paint Unlocked：OcbCustomTextures 版本不对",
        "tchinese": "Paint Unlocked：OcbCustomTextures 版本不對",
    },
    "puWrongOcbText": {
        "english": [
            "Paint Unlocked only works with its own version of OcbCustomTextures. Another version is installed here:",
            "Don't open a world yet. It may not load, or your custom paints may look wrong.",
            "Quit the game and delete the folder or file shown above. Then make sure the OcbCustomTextures from your Paint Unlocked download is installed.",
        ],
        "german": [
            "Paint Unlocked funktioniert nur mit seiner eigenen Version von OcbCustomTextures. Hier ist eine andere Version installiert:",
            "Öffne noch keine Welt. Sie lädt vielleicht nicht, oder deine eigenen Farben sehen falsch aus.",
            "Beende das Spiel und lösche den oben angezeigten Ordner oder die Datei. Stelle dann sicher, dass das OcbCustomTextures aus deinem Paint-Unlocked-Download installiert ist.",
        ],
        "spanish": [
            "Paint Unlocked solo funciona con su propia versión de OcbCustomTextures. Aquí hay instalada otra versión:",
            "No abras ningún mundo todavía. Puede que no cargue o que tus pinturas personalizadas se vean mal.",
            "Cierra el juego y borra la carpeta o el archivo que aparece arriba. Después, asegúrate de tener instalado el OcbCustomTextures de tu descarga de Paint Unlocked.",
        ],
        "french": [
            "Paint Unlocked ne fonctionne qu'avec sa propre version d'OcbCustomTextures. Une autre version est installée ici :",
            "N'ouvrez pas encore de monde. Il pourrait ne pas se charger, ou vos peintures personnalisées pourraient mal s'afficher.",
            "Quittez le jeu et supprimez le dossier ou le fichier indiqué ci-dessus. Vérifiez ensuite que l'OcbCustomTextures fourni avec votre téléchargement de Paint Unlocked est bien installé.",
        ],
        "italian": [
            "Paint Unlocked funziona solo con la propria versione di OcbCustomTextures. Qui è installata un'altra versione:",
            "Non aprire ancora nessun mondo. Potrebbe non caricarsi, oppure le tue pitture personalizzate potrebbero apparire sbagliate.",
            "Esci dal gioco ed elimina la cartella o il file indicato qui sopra. Poi controlla che sia installato l'OcbCustomTextures incluso nel tuo download di Paint Unlocked.",
        ],
        "japanese": [
            "Paint Unlockedは専用版のOcbCustomTexturesでしか動作しません。別のバージョンが次の場所に入っています:",
            "まだワールドを開かないでください。読み込めなかったり、カスタムペイントが正しく表示されなかったりすることがあります。",
            "ゲームを終了して、上に表示されているフォルダーまたはDLLファイルを削除してください。その後、Paint Unlockedのダウンロードに入っているOcbCustomTexturesがインストールされていることを確認してください。",
        ],
        "koreana": [
            "Paint Unlocked는 전용 버전의 OcbCustomTextures에서만 작동합니다. 다른 버전이 다음 위치에 설치되어 있습니다:",
            "아직 월드를 열지 마세요. 월드가 로드되지 않거나 사용자 지정 페인트가 잘못 표시될 수 있습니다.",
            "게임을 종료하고 위에 표시된 폴더 또는 파일을 삭제하세요. 그런 다음 다운로드한 Paint Unlocked에 들어 있는 OcbCustomTextures가 설치되어 있는지 확인하세요.",
        ],
        "polish": [
            "Paint Unlocked działa tylko z własną wersją OcbCustomTextures. Tutaj zainstalowana jest inna wersja:",
            "Nie otwieraj jeszcze żadnego świata. Może się nie wczytać albo twoje własne farby mogą wyglądać źle.",
            "Wyjdź z gry i usuń folder lub plik pokazany powyżej. Potem sprawdź, czy zainstalowany jest OcbCustomTextures z pobranej paczki Paint Unlocked.",
        ],
        "brazilian": [
            "O Paint Unlocked só funciona com a própria versão do OcbCustomTextures. Outra versão está instalada aqui:",
            "Não abra nenhum mundo ainda. Ele pode não carregar, ou suas tintas personalizadas podem aparecer erradas.",
            "Saia do jogo e apague a pasta ou o arquivo mostrado acima. Depois, confira se o OcbCustomTextures do seu download do Paint Unlocked está instalado.",
        ],
        "russian": [
            "Paint Unlocked работает только со своей версией OcbCustomTextures. Здесь установлена другая версия:",
            "Пока не открывайте миры. Мир может не загрузиться, или ваши пользовательские краски могут выглядеть неправильно.",
            "Выйдите из игры и удалите папку или файл, указанные выше. Затем убедитесь, что установлен OcbCustomTextures из скачанного архива Paint Unlocked.",
        ],
        "turkish": [
            "Paint Unlocked yalnızca kendi OcbCustomTextures sürümüyle çalışır. Burada başka bir sürüm yüklü:",
            "Henüz bir dünya açma. Dünya yüklenmeyebilir veya özel boyaların yanlış görünebilir.",
            "Oyundan çık ve yukarıda gösterilen klasörü veya dosyayı sil. Ardından, indirdiğin Paint Unlocked ile gelen OcbCustomTextures'ın yüklü olduğundan emin ol.",
        ],
        "schinese": [
            "Paint Unlocked 只能配合它自带的 OcbCustomTextures 使用。以下位置安装了另一个版本：",
            "请先不要打开任何世界。世界可能无法加载，自定义油漆也可能显示不正常。",
            "请退出游戏并删除上面列出的文件夹或 DLL 文件，然后确认已安装 Paint Unlocked 下载包里的 OcbCustomTextures。",
        ],
        "tchinese": [
            "Paint Unlocked 只能搭配它自帶的 OcbCustomTextures 使用。以下位置安裝了另一個版本：",
            "請先不要開啟任何世界。世界可能無法載入，自訂填色也可能顯示異常。",
            "請退出遊戲並刪除上面列出的資料夾或 DLL 檔案，然後確認已安裝 Paint Unlocked 下載檔裡的 OcbCustomTextures。",
        ],
    },
}


def cell(key, column):
    text = TEXTS[key][column]
    if isinstance(text, list):
        first, warning, fix = text
        text = "\\n\\n".join([first, "{0}", warning, fix])
    if not text or "\n" in text or any(dash in text for dash in "\u2013\u2014"):
        raise SystemExit(f"{key} / {column}: empty, or has a line break or a long dash")
    return text


def main():
    out = io.StringIO()
    rows = csv.writer(out, lineterminator="\r\n")
    rows.writerow(["Key", "File", "Type", "UsedInMainMenu", "NoTranslate"] + COLUMNS)
    for key in TEXTS:
        rows.writerow([key, "UI", "Mod", "x", ""] + [cell(key, c) for c in COLUMNS])
    config = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Config")
    for name in ("Localization.csv", "Localization.txt"):
        with open(os.path.join(config, name), "w", encoding="utf-8", newline="") as f:
            f.write(out.getvalue())
    print(f"{len(TEXTS)} keys, {len(COLUMNS)} languages")


main()

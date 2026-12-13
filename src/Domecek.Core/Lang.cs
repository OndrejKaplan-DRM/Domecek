using System.Text.RegularExpressions;

namespace Domecek;

public enum Language { Cs, En }

/// <summary>Czech and English texts of the interface and of the game's messages.</summary>
public static class Lang
{
    public static Language Current = Language.Cs;

    /// <summary>Interface text by key; the key itself is the English text.</summary>
    public static string T(string en) => Current == Language.Cs && Cs.TryGetValue(en, out var cs) ? cs : en;

    private static readonly Dictionary<string, string> Cs = new()
    {
        // Main menu and pause
        ["New game"] = "Nová hra", ["Options"] = "Nastavení", ["Load game"] = "Nahrát hru", ["Save game"] = "Uložit hru",
        ["Quit game"] = "Ukončit hru", ["Resume"] = "Pokračovat", ["Restart level"] = "Začít level znovu", ["Quit to title"] = "Do hlavní nabídky",
        ["Paused"] = "Pauza", ["Back"] = "Zpět", ["Episode"] = "Epizoda", ["Choose episode"] = "Vyber epizodu", ["Difficulty"] = "Obtížnost",
        ["empty"] = "prázdná", ["Slot"] = "Pozice",
        ["I'm too young to die"] = "Jsem moc mladý na smrt", ["Hey, not too rough"] = "Hlavně ne moc zhurta", ["Hurt me plenty"] = "Pořádně mě zraň",
        ["Ultra-Violence"] = "Ultranásilí", ["Nightmare!"] = "Noční můra!",
        ["Lots of health, gentle enemies"] = "Hodně zdraví, mírní nepřátelé", ["A little easier than normal"] = "O něco lehčí než obvykle",
        ["The intended challenge"] = "Zamýšlená výzva", ["Faster, angrier, more of them"] = "Víc nepřátel a zuřivějších",
        ["Fast respawning monsters. Not fair."] = "Rychlí a znovu ožívající. Nefér.",
        // Options
        ["Controls"] = "Ovládání", ["Video"] = "Obraz", ["Sound"] = "Zvuk", ["Game"] = "Hra", ["Keys"] = "Klávesy",
        ["Mouse speed"] = "Citlivost myši", ["Mouse look"] = "Rozhlížení myší", ["Invert mouse"] = "Obrátit osu myši", ["Always run"] = "Vždy běžet",
        ["Crouch toggle"] = "Přikrčení přepínačem", ["HUD"] = "Ukazatele", ["Field of view"] = "Zorné pole", ["Depth of field"] = "Hloubka ostrosti",
        ["Render scale"] = "Rozlišení scény", ["Surface detail"] = "Detail povrchů", ["Sound volume"] = "Hlasitost zvuků", ["Music volume"] = "Hlasitost hudby",
        ["Smart monsters"] = "Chytří nepřátelé", ["Language"] = "Jazyk", ["Show messages"] = "Zprávy na obrazovce", ["Crosshair"] = "Zaměřovač",
        ["On"] = "Zap", ["Off"] = "Vyp", ["Modern"] = "Moderní", ["Minimal"] = "Jen zaměřovač", ["None"] = "Vypnuto",
        ["High"] = "Vysoký", ["Medium"] = "Střední", ["Low"] = "Nízký",
        ["How fast the view follows the mouse"] = "Jak rychle se pohled otáčí za myší",
        ["Look up and down with the mouse"] = "Pohled nahoru a dolů myší", ["Moving the mouse up looks down"] = "Pohyb myši nahoru sklopí pohled dolů",
        ["Shift walks instead"] = "Shift naopak zpomalí na chůzi", ["Press C once to crouch, again to stand"] = "C jednou stiskni pro přikrčení, podruhé pro postavení",
        ["Health, armour and ammunition on screen"] = "Zdraví, brnění a střelivo na obrazovce",
        ["Wider sees more, narrower looks closer"] = "Širší ukáže víc, užší přiblíží", ["Slight blur very near and very far"] = "Lehké rozmazání velmi blízko a velmi daleko",
        ["Lower is faster on weak graphics cards"] = "Nižší je rychlejší na slabé grafice",
        ["Relief of walls and floors: 0.5 cm voxels traced per pixel"] = "Reliéf zdí a podlah: voxely 0,5 cm sledované po pixelech",
        ["Enemies flank, dodge and keep out of each other's line of fire"] = "Nepřátelé obcházejí, uhýbají a nestřílí si do zad",
        ["Pick-up messages and hints"] = "Hlášky o sebraných věcech a nápovědy",
        // Keys page
        ["Move"] = "Pohyb", ["Turn / look"] = "Otáčení / rozhlížení", ["Fire"] = "Střelba", ["Use, open"] = "Použít, otevřít", ["Jump"] = "Skok", ["Crouch"] = "Přikrčení",
        ["Run"] = "Běh", ["Weapons"] = "Zbraně", ["Map"] = "Mapa", ["Centre the view"] = "Vycentrovat pohled", ["Quick save / load"] = "Rychle uložit / nahrát",
        ["Menu, pause"] = "Nabídka, pauza", ["Mouse"] = "Myš", ["Wheel"] = "Kolečko", ["Space"] = "Mezerník",
        ["Left button"] = "Levé tlačítko", ["Right button"] = "Pravé tlačítko", ["Middle button"] = "kolečko (stisk)",
        ["Right Ctrl"] = "pravý Ctrl", ["Left Ctrl"] = "levý Ctrl", ["Look up / down"] = "Pohled nahoru / dolů",
        // Footer
        ["select"] = "výběr", ["change"] = "změnit", ["confirm"] = "potvrdit", ["back"] = "zpět",
        ["Press Enter"] = "Stiskni Enter", ["Press use to restart"] = "Stiskni Použít (E) a začni znovu",
        // Intermission
        ["finished"] = "dokončen", ["Kills"] = "Zabití", ["Items"] = "Předměty", ["Secrets"] = "Tajné skrýše", ["Time"] = "Čas", ["Par"] = "Limit",
        ["Next"] = "Další", ["Press fire or Enter"] = "Pokračuj střelbou nebo klávesou Enter",
        ["The episode is over. Well done."] = "Epizoda skončila. Výborně.",
        ["Loading"] = "Načítám", ["Building models"] = "Stavím modely",
        ["Jump: Space   ·   Crouch: C or left Ctrl"] = "Skok: mezerník   ·   Přikrčení: C nebo levý Ctrl",
        ["Health"] = "Zdraví", ["Armour"] = "Brnění", ["Ammo"] = "Střelivo",
        ["Game saved."] = "Hra uložena.", ["Game loaded."] = "Hra nahrána.",
    };

    // ------------------------------------------------------------------ game messages

    private static readonly Dictionary<string, string> Messages = new()
    {
        ["Picked up the armor."] = "Sebral jsi brnění.", ["Picked up the MegaArmor!"] = "Sebral jsi těžké brnění!",
        ["Picked up a health bonus."] = "Bonus ke zdraví.", ["Picked up an armor bonus."] = "Bonus k brnění.", ["Supercharge!"] = "Superdobití!",
        ["Picked up a stimpack."] = "Sebral jsi injekci.", ["Picked up a medikit that you REALLY need!"] = "Lékárnička, kterou OPRAVDU potřebuješ!",
        ["Picked up a medikit."] = "Sebral jsi lékárničku.",
        ["Picked up a blue keycard."] = "Modrá karta.", ["Picked up a yellow keycard."] = "Žlutá karta.", ["Picked up a red keycard."] = "Červená karta.",
        ["Picked up a blue skull key."] = "Modrý lebkový klíč.", ["Picked up a yellow skull key."] = "Žlutý lebkový klíč.", ["Picked up a red skull key."] = "Červený lebkový klíč.",
        ["Invulnerability!"] = "Nezranitelnost!", ["Berserk!"] = "Berserk!", ["Partial Invisibility"] = "Částečná neviditelnost",
        ["Radiation Shielding Suit"] = "Ochranný oblek", ["Computer Area Map"] = "Počítačová mapa", ["Light Amplification Visor"] = "Brýle pro noční vidění",
        ["Picked up a clip."] = "Sebral jsi zásobník.", ["Picked up a box of bullets."] = "Krabice nábojů.", ["Picked up a rocket."] = "Sebral jsi raketu.",
        ["Picked up a box of rockets."] = "Bedna raket.", ["Picked up an energy cell."] = "Energetický článek.", ["Picked up an energy cell pack."] = "Balík energetických článků.",
        ["Picked up 4 shotgun shells."] = "Čtyři náboje do brokovnice.", ["Picked up a box of shotgun shells."] = "Krabice nábojů do brokovnice.",
        ["Picked up a backpack full of ammo!"] = "Batoh plný střeliva!", ["You got the BFG9000!  Oh, yes."] = "Máš BFG9000! Ó ano.",
        ["You got the chaingun!"] = "Máš kulomet!", ["A chainsaw!  Find some meat!"] = "Motorová pila! Najdi maso!",
        ["You got the rocket launcher!"] = "Máš raketomet!", ["You got the plasma gun!"] = "Máš plazmovou pušku!",
        ["You got the shotgun!"] = "Máš brokovnici!", ["You got the super shotgun!"] = "Máš dvouhlavňovou brokovnici!", ["MegaSphere!"] = "Megakoule!",
        ["A secret is revealed!"] = "Objevil jsi tajnou skrýš!",
        ["Degreelessness Mode On"] = "Nesmrtelnost zapnuta", ["Degreelessness Mode Off"] = "Nesmrtelnost vypnuta",
        ["Very Happy Ammo Added"] = "Všechny zbraně, střelivo i klíče", ["Ammo (no keys) Added"] = "Všechny zbraně a střelivo",
        ["No Clipping Mode ON"] = "Procházení zdmi zapnuto", ["No Clipping Mode OFF"] = "Procházení zdmi vypnuto",
        ["You can't save if you aren't playing!"] = "Uložit jde jen během hry!",
    };

    private static readonly Regex NeedKey = new(@"^You need a (\w+) key to open this door$");

    /// <summary>Translates a message the game produced (English) into the current language.</summary>
    public static string Message(string en)
    {
        if (en == null || Current == Language.En) return en;
        if (Messages.TryGetValue(en, out var cs)) return cs;
        var m = NeedKey.Match(en);
        if (m.Success)
        {
            string c = m.Groups[1].Value switch { "blue" => "modrý", "yellow" => "žlutý", "red" => "červený", _ => m.Groups[1].Value };
            return $"K otevření potřebuješ {c} klíč.";
        }
        return en;
    }

    /// <summary>All interface keys that have no Czech text (for the tests).</summary>
    public static IEnumerable<string> MissingCzech(IEnumerable<string> keys) => keys.Where(k => !Cs.ContainsKey(k));
}

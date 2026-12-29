namespace Clarity.Speech;

public record Goal(string Name, double Value, double Target, string Unit)
{
    public double Percent => Math.Min(100, 100 * Value / Target);
    public string Summary => $"{Name}   ·   {Value:0.#} / {Target} {Unit}";
}

public static class StudioGuide
{
    public static readonly string[] Languages = ["English", "Cebuano", "Tagalog", "Mixed"];
    public static readonly string[] Voices = ["Normal", "Quiet", "Loud"];

    private static readonly string[][] Lines = [
        [
            "We have a few minutes before the meeting. Let’s check the sound together.",
            "Please leave the green folder on the desk beside the window.",
            "I can see the ship from my seat. Did you see the sheep on the hill?",
            "The rain stopped just in time for our walk to the market.",
            "Say each pair slowly. Ship and sheep. Full and fool. Bed and bad.",
            "I’ll share the updated plan today. Can you review the last two pages before Friday?",
            "We need a little more time to finish the project. I will send the new schedule tonight.",
            "A quiet voice can still be clear. Take a breath and tell me what happened."
        ],
        [
            "Maayong buntag sa tanan. Klaro ra ba ninyo ang akong tingog?",
            "Magkita ta ugma sa buntag sa atubangan sa eskwelahan.",
            "Palihog ko ug abli sa bintana kay init kaayo dinhi.",
            "Nihunong na ang ulan. Mangadto ta sa merkado aron mamalit ug isda.",
            "Naa pa koy pangutana bahin sa atong gisabutan gahapon.",
            "Kung naa kay oras unya, tabangi ko palihog sa akong buluhaton.",
            "Nalingaw kaayo mi sa among paglakaw daplin sa dagat.",
            "Dili pa ko sigurado sa oras. Tawagan lang tika inig abot nako sa balay."
        ],
        [
            "Magandang umaga sa inyong lahat. Naririnig ba ninyo ako nang malinaw?",
            "Magkita tayo bukas ng umaga sa harap ng paaralan.",
            "Pakibukas ang bintana para makapasok ang sariwang hangin.",
            "Tumila na ang ulan. Puwede na tayong pumunta sa palengke.",
            "May tanong pa ako tungkol sa pinag-usapan natin kahapon.",
            "Kapag may oras ka mamaya, samahan mo akong bumili ng tinapay.",
            "Masarap maglakad sa tabing dagat habang papalubog ang araw.",
            "Hindi ko pa alam kung anong oras ako makakauwi. Tatawag ako mamaya."
        ],
        [
            "Good morning sa tanan. Ready na ba kayo para sa meeting natin?",
            "I’ll send the file unya. Pakitingnan na lang kung tama ang mga pangalan.",
            "Pwede ta mag-start now? May tanong lang ako bago tayo magsimula.",
            "Salamat kaayo sa help. Mas madali na ang trabaho natin ngayon.",
            "I’ll check the schedule karon. Hintayin mo lang ang tawag ko.",
            "Klaro ra ang audio? Pakiulit ang last part ng sinabi mo.",
            "Human na ko sa report. I’ll share my screen para makita ninyo.",
            "Let’s take a break sa ta. Balik tayo pagkatapos ng sampung minuto."
        ]
    ];

    public static Reading Suggest(IReadOnlyList<Take> takes, string? language = null, string? voice = null, int skip = 0)
    {
        var choices = from v in Voices
                      where voice == null || voice == v
                      from l in Languages
                      where language == null || language == l
                      let done = takes.Where(t => t.Prompt.Language == l && t.Prompt.Voice == v).ToList()
                      orderby done.Count, done.Sum(t => t.Levels.SpeechSeconds)
                      select (l, v, done);
        var choice = choices.First();
        var pack = Lines[Array.IndexOf(Languages, choice.l)];
        var ordered = pack.OrderBy(p => choice.done.Count(t => t.Prompt.Text == p)).ToArray();
        return new(choice.l, choice.v, ordered[skip % ordered.Length]);
    }

    public static List<Goal> Goals(IReadOnlyList<Take> takes)
    {
        var clean = takes.Where(t => t.Levels.Snr >= 20).ToArray();
        var pitches = clean.Where(t => t.Prompt.Voice == "Normal" && t.Levels.Pitch > 0)
            .Select(t => t.Levels.Pitch).Order().ToArray();
        double high = pitches.Length < 3 ? double.PositiveInfinity : pitches[pitches.Length / 2] * Math.Pow(2, .25);
        double Minutes(Func<Measures, bool> where) => clean.Select(t => t.Levels).Where(where).Sum(m => m.SpeechSeconds) / 60;
        return [
            new("Conversational",Minutes(m=>m.Lufs>=-28 && m.Lufs<=-18 && m.Pitch<high),15,"min"),
            new("Quiet",Minutes(m=>m.Lufs< -28),5,"min"),
            new("Loud or high",Minutes(m=>m.Lufs> -18 || (m.Lufs>=-28 && m.Pitch>=high)),5,"min"),
            new("Mixed sentences",clean.Count(t=>t.Prompt.Language=="Mixed"),40,"takes")
        ];
    }
}

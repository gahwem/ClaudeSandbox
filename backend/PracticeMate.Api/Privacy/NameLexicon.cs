namespace PracticeMate.Api.Privacy;

/// <summary>
/// Small built-in lexicon used to catch names of people who are NOT in the practice directory
/// (relatives, callers, third parties). Deliberately excludes names that are also everyday words
/// (Will, May, Mark, Rose, Grace, Bill, Pat, ...). A production deployment would load a larger list per locale.
/// </summary>
internal static class NameLexicon
{
    public static readonly HashSet<string> FirstNames = new(
        """
        aaron adam adrian aisha alan albert alessandro alex alexander alexandra alfred alice alina alison amanda amelia amy ana andre andrea andreas andrew angela anita ann anna anne annette anthony antoine anton antonio arthur ashley barbara beatrice ben benjamin bernard bernhard beth betty brian bruno camille carl carla carlos carmen carol caroline catherine cedric charles charlotte chiara chloe chris christian christina christine christoph christopher claire clara claude claudia colin craig daniel daniela darren david deborah denise dennis diana diane dominic dominik donald donna dorothy douglas edith edward elena eleanor elias elisabeth elizabeth ella ellen emil emilia emily emma eric erik erika ernst esther eva evelyn fabian fabio felix fiona florian frances francesca francesco francois frank franz fred frederic gabriel gabriele gareth gary gemma george georg gerald gerhard giovanni giulia giuseppe gordon graham gregor gregory guido gustav hanna hannah hans harold harry heidi heinz helen helena helga henry herbert hugo ian ingrid irene isabel isabella isabelle jack jacob jacqueline jakob james jamie jana jane janet jason jean jeanne jennifer jeremy jessica joan joanna joanne joel johann johanna johannes john jonas jonathan jose josef joseph joshua judith julia julian julie juliette jurg jurgen karen karin karl katarina kate katharina katherine kathleen katja katrin keith kelly kenneth kevin klaus konrad kurt lara larissa laura lauren laurent lea leah leo leon leonie liam lina linda lisa louis louise luca lucas lucia lucie lucy ludwig luis luisa lukas madeleine manfred manuel manuela marc marcel marco marcus margaret margrit maria marianne marie marina mario marion markus marlene marta martha martin martina mary mathias matteo matthew matthias maurice maximilian megan melanie melissa michael michel michele michelle miguel mohamed mohammed monica monika moritz nadia nadine natalie natasha nathalie nathan neil nicholas nicola nicolas nicole nigel nina noah noemi nora norbert oliver olivia olivier oscar oskar otto pamela paolo pascal patricia patrick paul paula paulo pedro peter petra philip philipp philippe pierre rachel rafael ralph raphael rebecca regina reto richard rita robert roberta roberto robin roger roland rolf roman ronald rosa rosemary ruth ryan sabine sabrina sally samantha samuel sandra sara sarah scott sean sebastian selina sharon sheila silvia simon simone sofia sonia sonja sophia sophie stefan stefanie stephan stephanie stephen steven stuart susan susanna susanne suzanne sven sylvia tamara tanja teresa theo theresa thomas tim timothy tina tobias tom toni tony tracy ueli ulrich ursula urs valentin valentina valerie vanessa vera verena veronica victor victoria vincent walter werner wilhelm william wolfgang yannick yvonne zoe
        """.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Capitalised words that must never be treated as (part of) a person's name.</summary>
    public static readonly HashSet<string> StopWords = new(
        """
        i a an the and or but if is it its im ive id we you he she they my your our his her their this that these those
        monday tuesday wednesday thursday friday saturday sunday montag dienstag mittwoch donnerstag freitag samstag sonntag
        january february march april may june july august september october november december
        dear hello hi hey thanks thank regards sincerely best kind many yours cheers please sorry yes no ok okay
        doctor dr nurse reception receptionist practice surgery clinic team staff manager pharmacy pharmacist hospital department
        patient appointment prescription referral letter request urgent re fwd subject from to
        on in at for with about as by of mr mrs ms miss sir madam
        could can would will should may might must do does did have has had am are was were be been
        what when where why who how which also just not now today tomorrow yesterday
        gp nhs ahv iban dob id tel phone email mobile address
        """.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}

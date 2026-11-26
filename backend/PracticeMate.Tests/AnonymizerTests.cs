using PracticeMate.Api.Privacy;

namespace PracticeMate.Tests;

public class AnonymizerTests
{
    private static readonly KnownPerson Anna = new(PersonKind.Patient, "P1", "Anna", "Müller", new DateOnly(1981, 3, 14),
        "Seestrasse 12, 8002 Zürich", "+41 79 412 33 18", "anna.mueller@example.ch", "756.4821.3390.17");
    private static readonly KnownPerson Hans = new(PersonKind.Patient, "P2", "Hans", "Keller", new DateOnly(1946, 1, 30),
        "Bahnhofstrasse 45, 8001 Zürich", "+41 44 211 90 12", "hans.keller@example.ch", "756.3310.5527.91");
    private static readonly KnownPerson James = new(PersonKind.Patient, "P3", "James", "O'Connor", new DateOnly(1975, 5, 17));
    private static readonly KnownPerson Weber = new(PersonKind.Staff, "S1", "Martin", "Weber");

    private static AnonymizationSession Session(params KnownPerson[] focus) =>
        new Anonymizer(new PersonDirectory([Anna, Hans, James, Weber]),
            new AnonymizerOptions { PracticeName = "Seefeld Family Practice", Today = new DateOnly(2026, 11, 26) }).CreateSession(focus);

    private const string Prescription =
        """
        Good morning,

        I have nearly run out of my thyroid tablets (levothyroxine 75 micrograms). Could you send a repeat prescription?

        My date of birth is 14.03.1981 and my mobile is 079 412 33 18. You can also mail anna.mueller@example.ch.

        Many thanks,
        Anna Müller
        """;

    [Fact]
    public void Removes_every_identifier_of_the_focus_patient()
    {
        var s = Session(Anna);
        var result = s.Anonymize(Prescription);

        Assert.DoesNotContain("Anna", result);
        Assert.DoesNotContain("Müller", result);
        Assert.DoesNotContain("14.03.1981", result);
        Assert.DoesNotContain("412 33 18", result);
        Assert.DoesNotContain("example.ch", result);
        Assert.Contains("[PATIENT_1]", result);
        Assert.Contains("[DATE_1]", result);
        Assert.Contains("[PHONE_1]", result);
        Assert.Contains("[EMAIL_1]", result);
        // Clinical/admin content needed to do the job survives.
        Assert.Contains("levothyroxine 75 micrograms", result);
        Assert.True(s.LeakCheck(result).Ok);
    }

    [Fact]
    public void Round_trip_restores_the_original_text_exactly()
    {
        var s = Session(Anna);
        Assert.Equal(Prescription, s.Reidentify(s.Anonymize(Prescription)));
    }

    [Fact]
    public void Finds_directory_patients_that_are_not_in_focus_and_unknown_third_parties()
    {
        var s = Session();
        var result = s.Anonymize(
            """
            I'm writing on behalf of my father Hans Keller (born 30 January 1946), a patient of Dr Weber.
            You can reach me on +41 79 555 01 22.

            Kind regards,
            Karin Keller
            """);

        Assert.DoesNotContain("Keller", result);
        Assert.DoesNotContain("Hans", result);
        Assert.DoesNotContain("Karin", result);
        Assert.DoesNotContain("Weber", result);
        Assert.DoesNotContain("1946", result);
        Assert.DoesNotContain("555 01 22", result);
        Assert.Contains("[PATIENT_1]", result);
        Assert.True(s.LeakCheck(result).Ok);
    }

    [Theory]
    [InlineData("Please call Mrs Meier back, her daughter Ruth may pick up.", "Meier")]
    [InlineData("My name is Thandiwe Nkosi and I would like to register.", "Nkosi")]
    [InlineData("My wife Laura and our son Elias would like to register.", "Elias")]
    [InlineData("AHV number 756.5512.8840.23 for the form", "5512")]
    [InlineData("Please post it to Zollikerstrasse 8, 8008 Zürich.", "Zollikerstrasse")]
    [InlineData("Send it to 12 High Street, please. Postcode SW1A 1AA.", "SW1A")]
    [InlineData("My NHS number is 943 476 5919.", "476")]
    [InlineData("Refund to IBAN CH93 0076 2011 6238 5295 7 please", "6238")]
    [InlineData("Our insured person, insurance number 80756000123456789.", "80756000123456789")]
    [InlineData("See https://portal.example.org/u/88213 for the form", "88213")]
    [InlineData("Patient Mueller, Anna phoned again", "Mueller")]
    [InlineData("J'habite rue du Lac 14 à Lausanne", "Lac")]
    public void Masks_identifier(string text, string mustNotAppear)
    {
        var result = Session().Anonymize(text);
        Assert.DoesNotContain(mustNotAppear, result);
    }

    [Theory]
    [InlineData("Could I move my appointment to any afternoon after 3pm next week?")]
    [InlineData("I take 2 tablets of paracetamol 500 mg up to 4 times a day.")]
    [InlineData("The appointment is on 03.12.2026 at 14:30 in room 2.")]
    [InlineData("Please place the order via the pharmacy and route it to reception.")]
    [InlineData("Received: 2026-11-26 07:52")]
    public void Leaves_non_identifying_text_untouched(string text)
    {
        Assert.Equal(text, Session().Anonymize(text));
    }

    [Fact]
    public void Same_value_gets_the_same_placeholder_across_texts_in_one_session()
    {
        var s = Session(Anna);
        var a = s.Anonymize("Anna Müller called from 079 412 33 18.");
        var b = s.Anonymize("Call back 079 412 33 18 and ask for Anna.");
        Assert.Equal("[PATIENT_1] called from [PHONE_1].", a);
        Assert.Equal("Call back [PHONE_1] and ask for [PATIENT_1_FIRSTNAME].", b);
    }

    [Fact]
    public void Model_can_use_placeholders_for_values_it_never_saw()
    {
        var s = Session(Anna);
        s.Anonymize("Letter for Anna Müller");
        var letter = s.Reidentify("[PATIENT_1]\n[PATIENT_1_ADDRESS]\nDate of birth: [PATIENT_1_DOB]\n[PRACTICE]");
        Assert.Equal("Anna Müller\nSeestrasse 12, 8002 Zürich\nDate of birth: 14.03.1981\nSeefeld Family Practice", letter);
        Assert.Contains("[PATIENT_1_ADDRESS]", s.DescribePersonTokens());
    }

    [Fact]
    public void Handles_possessives_apostrophe_names_and_practice_name()
    {
        var s = Session(James);
        var result = s.Anonymize("James O'Connor's certificate from Seefeld Family Practice. O'Connor will collect it.");
        Assert.Equal("[PATIENT_1]'s certificate from [PRACTICE]. [PATIENT_1_LASTNAME] will collect it.", result);
    }

    [Fact]
    public void Leak_check_blocks_text_that_still_contains_known_identifiers()
    {
        var s = Session(Anna);
        Assert.False(s.LeakCheck("Dear Frau Müller, your prescription is ready.").Ok);
        Assert.False(s.LeakCheck("Reach her on 0794123318").Ok);
        Assert.False(s.LeakCheck("born 14.03.1981").Ok);
        Assert.False(s.LeakCheck("write to someone@example.org").Ok);
        Assert.True(s.LeakCheck("Dear [PATIENT_1], your prescription is ready.").Ok);
    }

    [Fact]
    public void Unknown_placeholders_from_the_model_are_reported_not_resolved()
    {
        var s = Session(Anna);
        s.Anonymize("Anna Müller");
        Assert.Equal(["[PATIENT_7]"], s.UnknownTokens("Dear [PATIENT_1] and [PATIENT_7]"));
        Assert.Equal("Dear Anna Müller and [PATIENT_7]", s.Reidentify("Dear [PATIENT_1] and [PATIENT_7]"));
    }

    [Fact]
    public void Recent_dates_are_kept_unless_mask_all_dates_is_on()
    {
        var strict = new Anonymizer(new PersonDirectory([]), new AnonymizerOptions { MaskAllDates = true, Today = new DateOnly(2026, 11, 26) }).CreateSession();
        Assert.Equal("The appointment is on [DATE_1].", strict.Anonymize("The appointment is on 03.12.2026."));
        Assert.Equal("Operation was on [DATE_1].", Session().Anonymize("Operation was on 12 March 2019."));
    }

    [Fact]
    public void System_prompts_pass_through_unchanged()
    {
        var s = Session(Anna);
        foreach (var prompt in new[] { PracticeMate.Api.Ai.Prompts.Triage, PracticeMate.Api.Ai.Prompts.Letter, PracticeMate.Api.Ai.Prompts.Chat })
            Assert.Equal(prompt, s.Anonymize(prompt));
    }
}

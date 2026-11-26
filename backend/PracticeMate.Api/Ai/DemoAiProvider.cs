using System.Text.Json;
using System.Text.RegularExpressions;

namespace PracticeMate.Api.Ai;

/// <summary>
/// Offline stand-in for a real model so the whole product can be tried without an API key and without any
/// data leaving the machine. It is a small rule engine, not an AI: it reads the same anonymised prompt a real
/// provider would get and produces plausible output containing the same placeholders.
/// </summary>
public sealed class DemoAiProvider : IAiProvider
{
    public string Key => "demo";
    public bool IsRemote => false;

    private static readonly Regex PersonToken = new(@"\[(?:PATIENT|NAME|STAFF)_\d+\]", RegexOptions.Compiled);

    public async Task<AiProviderResponse> CompleteAsync(AiProviderRequest request, CancellationToken ct)
    {
        await Task.Delay(450, ct); // make the UI's loading states visible
        var last = request.Messages.LastOrDefault(m => m.Role == "user")?.Content ?? "";
        // The practice placeholder is announced in the system prompt when a practice name is configured.
        if (request.System.Contains("[PRACTICE] =") && !last.Contains("[PRACTICE]")) last += "\n\nPractice: [PRACTICE]";
        var text = request.Purpose switch
        {
            AiPurposes.Triage => Triage(last),
            AiPurposes.Letter => Letter(last),
            AiPurposes.Test => "OK",
            _ => Chat(last),
        };
        var inTokens = (request.System.Length + request.Messages.Sum(m => m.Content.Length)) / 4;
        return new AiProviderResponse(text, "demo-offline-rules", inTokens, text.Length / 4);
    }

    private static string Field(string prompt, string label)
    {
        var m = Regex.Match(prompt, $@"^{Regex.Escape(label)}:[ \t]*(.*)$", RegexOptions.Multiline);
        return m.Success ? m.Groups[1].Value.Trim() : "";
    }

    private static string Block(string prompt, string tag)
    {
        var m = Regex.Match(prompt, $@"<{tag}>\s*(.*?)\s*</{tag}>", RegexOptions.Singleline);
        return m.Success ? m.Groups[1].Value : "";
    }

    private static readonly (string Category, string[] Words)[] Rules =
    [
        ("complaint", ["complain", "unacceptable", "disappointed", "rude", "appalling", "formal complaint"]),
        ("prescription", ["prescription", "repeat", "medication", "tablets", "inhaler", "refill", "run out", "ran out", "pharmacy"]),
        ("sick_note", ["sick note", "fit note", "medical certificate", "certificate", "off work", "employer"]),
        ("test_results", ["result", "blood test", "bloods", "x-ray", "scan", "smear", "lab"]),
        ("referral", ["referral", "referred", "specialist", "hospital", "physio", "dermatolog", "cardiolog"]),
        ("billing", ["invoice", "bill ", "payment", "refund", "charged"]),
        ("records_admin", ["records", "new address", "moved", "change of address", "register", "registration", "insurance", "form", "update my details"]),
        ("appointment", ["appointment", "book", "reschedule", "cancel", "slot", "see the doctor", "see a doctor", "come in"]),
        ("clinical_query", ["pain", "symptom", "rash", "fever", "worried", "dizzy", "side effect", "swollen", "cough", "breath"]),
    ];

    private static string Triage(string prompt)
    {
        var body = Block(prompt, "message");
        var subject = Field(prompt, "Subject");
        var haystack = (subject + "\n" + body).ToLowerInvariant();
        var flagged = Field(prompt, "Local safety rules flagged");
        var hasFlags = flagged.Length > 0 && !flagged.StartsWith("none", StringComparison.OrdinalIgnoreCase);

        var category = Rules
            .Select(r => (r.Category, Score: r.Words.Count(haystack.Contains)))
            .Where(r => r.Score > 0)
            .OrderByDescending(r => r.Score)
            .Select(r => r.Category)
            .FirstOrDefault() ?? "other";

        var urgency = hasFlags ? "urgent"
            : Regex.IsMatch(haystack, @"\b(urgent|asap|as soon as possible|run out|ran out|today|tomorrow|immediately)\b") || category == "complaint" ? "soon"
            : "routine";
        var needsClinician = hasFlags || category is "clinical_query" or "sick_note" or "test_results";

        var senderLine = Field(prompt, "Sender");
        // A note written by staff (e.g. a phone note) is answered to the patient it is about, not to the colleague.
        var patientToken = Regex.Match(prompt, @"\[PATIENT_\d+\]");
        var who = PersonToken.Match(senderLine) is { Success: true } s && !s.Value.StartsWith("[STAFF") ? s.Value
            : patientToken.Success ? patientToken.Value
            : PersonToken.Match(body) is { Success: true } b ? b.Value : null;
        var whoText = who ?? "The sender";
        var greeting = who != null ? $"Dear {who}," : "Hello,";

        var (topic, action, reply, tasks) = category switch
        {
            "prescription" => ("asks for a repeat prescription",
                "Check the repeat list in the practice system, confirm the item is due and authorised, then send it to the prescriber's signing queue.",
                "Thank you for your message. We have passed your repeat prescription request to the prescribing team. Requests are normally ready within two working days; we will let you know if the doctor needs to speak to you first.",
                new[] { T("Process repeat prescription request", "admin", hasFlags ? 0 : 1) }),
            "appointment" => ("asks about an appointment",
                "Open the appointment book in the practice system, find a suitable slot and confirm it with the sender.",
                "Thank you for getting in touch. We are checking the appointment book and a member of the reception team will contact you with the next available options.",
                new[] { T("Offer appointment slots to sender", "reception", 1) }),
            "test_results" => ("asks about test results",
                "Check in the practice system whether the results are back and have been reviewed by a clinician. Only share results that are marked as reviewed.",
                "Thank you for your message. We will check whether your results have been reviewed by the doctor and come back to you. If the doctor needs to discuss them with you, we will arrange a call.",
                new[] { T("Check result status and clinician comment", "admin", 1), T("Clinician to review results query", "gp", 2) }),
            "sick_note" => ("asks for a sick note / certificate",
                "Add the request to the clinician's document queue in the practice system with the dates requested.",
                "Thank you for your request. We have passed it to the doctor. Certificates are usually ready within three working days and we will tell you when it can be collected or sent.",
                new[] { T("Clinician to issue certificate", "gp", 2) }),
            "referral" => ("asks about a referral",
                "Look up the referral status in the practice system and chase the receiving service if it was sent more than four weeks ago.",
                "Thank you for your message. We are checking the status of your referral and will update you as soon as we hear from the service.",
                new[] { T("Check and chase referral status", "admin", 2) }),
            "billing" => ("has a billing question",
                "Look up the invoice in the practice system and check it against the appointment record.",
                "Thank you for contacting us about your invoice. We are looking into it and will reply with the details shortly.",
                new[] { T("Review invoice query", "admin", 3) }),
            "records_admin" => ("asks for an administrative change",
                "Update the demographic details in the practice system after verifying the sender's identity.",
                "Thank you for letting us know. We will update our records once we have verified the details, and confirm when this is done.",
                new[] { T("Verify identity and update record", "reception", 2) }),
            "complaint" => ("is making a complaint",
                "Acknowledge within the practice's complaints timeframe and pass to the practice manager. Do not reply in detail from reception.",
                "Thank you for taking the time to write to us, and we are sorry to hear about your experience. Your message has been passed to our practice manager, who will look into it and respond to you personally.",
                new[] { T("Acknowledge and investigate complaint", "practice_manager", 1) }),
            "clinical_query" => ("describes symptoms or a clinical concern",
                "Pass to the duty clinician for a decision. Reception should not advise.",
                "Thank you for your message. We have passed it to our clinical team, who will review it and contact you.",
                new[] { T("Duty clinician to review message", "gp", hasFlags ? 0 : 1) }),
            _ => ("sent a general enquiry",
                "Read the message and decide who in the team should deal with it.",
                "Thank you for your message. We have received it and a member of the team will get back to you.",
                new[] { T("Review general enquiry", "reception", 2) }),
        };

        if (hasFlags)
        {
            action = $"The local safety rules flagged: {flagged}. Tell the duty clinician now and try to reach the sender by phone. " + action;
            reply = "If you are feeling very unwell, or your symptoms are getting worse, please do not wait for a reply: call the emergency number or phone the practice straight away.\n\n" + reply;
        }

        var lines = body.Trim().Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
        if (lines.Count > 1 && lines[0].Length < 40 && lines[0].EndsWith(',')) lines.RemoveAt(0); // drop the greeting line
        var firstSentence = Regex.Match(string.Join(' ', lines), @"^.{0,220}?[.!?](?=\s|$)").Value;
        var summary = $"{whoText} {topic}." + (firstSentence.Length > 20 ? $" In their words: \"{firstSentence.Trim()}\"" : "");
        var practice = prompt.Contains("[PRACTICE]") ? "[PRACTICE]" : "The practice team";

        return JsonSerializer.Serialize(new
        {
            category,
            urgency,
            needs_clinician = needsClinician,
            summary,
            suggested_action = action,
            draft_reply = $"{greeting}\n\n{reply}\n\nKind regards,\nReception team\n{practice}",
            suggested_tasks = tasks,
        });

        static object T(string title, string role, int days) => new { title, assignee_role = role, due_in_days = days };
    }

    private static string Letter(string prompt)
    {
        var template = Field(prompt, "Template").Split(' ')[0];
        var patient = Regex.Match(Field(prompt, "Patient"), @"\[PATIENT_\d+\]").Value;
        var hasPatient = patient.Length > 0;
        var b = hasPatient ? patient[1..^1] : "";
        var signer = Field(prompt, "Signed by") is { Length: > 0 } sb ? sb : "Practice administration";
        var instructions = Block(prompt, "instructions");
        var today = Field(prompt, "Today");
        var practice = prompt.Contains("[PRACTICE]") ? "[PRACTICE]" : "The practice";
        var notes = instructions.Length > 0 ? instructions : "<details to be added by staff>";

        var patientBlock = hasPatient ? $"{patient}\n[{b}_ADDRESS]" : "<recipient name and address>";
        var dear = hasPatient ? $"Dear {patient}," : "Dear <name>,";
        var reLine = hasPatient ? $"{patient}, date of birth [{b}_DOB]" : "<patient name and date of birth>";

        var (recipient, subject, body) = template switch
        {
            "referral" => ("<receiving service / department>\n<address>",
                $"Referral: {reLine}",
                $"Dear colleague,\n\nWe would be grateful if you could see the above patient.\n\nPatient details\nName: {(hasPatient ? patient : "<name>")}\nDate of birth: {(hasPatient ? $"[{b}_DOB]" : "<date of birth>")}\nAddress: {(hasPatient ? $"[{b}_ADDRESS]" : "<address>")}\nTelephone: {(hasPatient ? $"[{b}_PHONE]" : "<telephone>")}\n\nReason for referral\n{notes}\n\nEnclosures: <summary printout from the practice system>\n\nPlease send the appointment directly to the patient and a copy of your report to the practice."),
            "recall" => (patientBlock, "Invitation to book an appointment",
                $"{dear}\n\nOur records show that you are due for the following: {notes}\n\nPlease contact the practice by phone or through our online booking to arrange a time that suits you. If you have already booked, you do not need to do anything.\n\nIf you have any questions, the reception team will be happy to help."),
            "results-normal" => (patientBlock, "Your recent test results",
                $"{dear}\n\nThe doctor has reviewed your recent results. {notes}\n\nYou do not need to do anything further. If you have questions, or if you feel unwell, please contact the practice."),
            "dna" => (patientBlock, "Missed appointment",
                $"{dear}\n\nWe missed you at your recent appointment ({notes}). We understand that plans change.\n\nIf you still need to be seen, please contact us to rebook. If you cannot attend a future appointment, letting us know at least 24 hours in advance allows us to offer the time to another patient."),
            "confirmation" => ("To whom it may concern", $"Confirmation regarding {reLine}",
                $"To whom it may concern,\n\nThis letter is issued at the request of the above-named patient, who is registered with our practice.\n\nWe confirm the following: {notes}\n\nPlease contact the practice if you need to verify this letter."),
            _ => (patientBlock, "<subject>", $"{dear}\n\n{notes}"),
        };

        return $"{practice}\n{today}\n\n{recipient}\n\nSubject: {subject}\n\n{body}\n\nYours sincerely,\n\n{signer}\n{practice}";
    }

    private static string Chat(string prompt)
    {
        var lower = prompt.ToLowerInvariant();
        var who = PersonToken.Match(prompt) is { Success: true } m ? m.Value : null;
        var practice = prompt.Contains("[PRACTICE]") ? "[PRACTICE]" : "the practice";

        if (Regex.IsMatch(lower, @"\b(reminder|remind|recall|invite|invitation)\b"))
            return $"Here is a short reminder you can adapt:\n\n\"{(who != null ? $"Dear {who}" : "Hello")}, this is a reminder from {practice}. You are due for an appointment with us. Please call the practice or use online booking to choose a time. If you have already booked, thank you – no action is needed.\"\n\nTip: keep text messages under 160 characters and never include results or diagnoses in a reminder.";
        if (Regex.IsMatch(lower, @"\b(summari[sz]e|summary|tl;dr|shorten)\b"))
        {
            var sentences = Regex.Split(prompt.ReplaceLineEndings(" "), @"(?<=[.!?])\s+").Where(s => s.Length > 25).Skip(1).Take(3).ToList();
            return "Summary (demo mode picks the key sentences rather than truly summarising):\n\n" +
                   (sentences.Count > 0 ? string.Join("\n", sentences.Select(s => "• " + s.Trim())) : "• The text was too short to summarise.");
        }
        if (Regex.IsMatch(lower, @"\b(checklist|procedure|process|steps|how do (i|we))\b"))
            return "A workable checklist:\n\n1. Confirm the request and who it is for.\n2. Verify the person's identity against the practice system.\n3. Do the work in the practice system (this assistant never writes to it).\n4. Record what was done and by whom.\n5. Tell the requester the outcome and the expected timeframe.\n6. Set a follow-up task if anything is outstanding.";

        var preview = prompt.Length > 400 ? prompt[..400] + "…" : prompt;
        return "You are using the offline demo provider, so this answer comes from simple built-in rules rather than a real AI model. " +
               "Connect the Claude API under Settings to get real answers.\n\n" +
               "What I can show you already is the privacy pipeline. This is exactly what would have left this computer for your last message:\n\n" +
               $"\"{preview}\"\n\n" +
               "Try asking for a reminder text, a summary of some pasted text, or a checklist.";
    }
}

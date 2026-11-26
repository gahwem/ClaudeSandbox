using Microsoft.EntityFrameworkCore;
using PracticeMate.Api.Endpoints;

namespace PracticeMate.Api.Data;

/// <summary>First-run demo content (all synthetic) so the prototype is usable straight away.</summary>
public static class DemoSeed
{
    public static async Task SeedAsync(AppDb db, PatientMatcher matcher, SettingsService settings)
    {
        if (await settings.GetAsync(SettingKeys.PracticeName) == null)
            await settings.SetAsync(SettingKeys.PracticeName, "Seefeld Family Practice");
        if (await db.Inbox.AnyAsync()) return;

        var today = DateTime.Today;
        async Task Add(DateTime at, string channel, string name, string contact, string subject, string body) =>
            await InboxEndpoints.CreateAsync(db, matcher, channel, name, contact, subject, body, at);

        await Add(today.AddHours(7).AddMinutes(52), "Web form", "Karin Keller", "karin.keller@example.ch", "Appointment for my father",
            """
            Hello,

            I'm writing on behalf of my father Hans Keller (born 30 January 1946), who is a patient of Dr Weber. He has had chest pain since this morning and gets short of breath on the stairs, but he says he doesn't want to bother anyone.

            Could he get an appointment this week? You can reach me on +41 79 555 01 22, or him at home on 044 211 90 12.

            Kind regards,
            Karin Keller
            """);

        await Add(today.AddHours(8).AddMinutes(14), "Email", "Anna Müller", "anna.mueller@example.ch", "Repeat prescription",
            """
            Good morning,

            I have nearly run out of my thyroid tablets (levothyroxine 75 micrograms) – I have about four days left. Could you please send a repeat prescription to the Bellevue pharmacy?

            My date of birth is 14.03.1981 and my mobile is 079 412 33 18 in case you need to reach me.

            Many thanks,
            Anna Müller
            """);

        await Add(today.AddHours(8).AddMinutes(40), "Phone note", "Petra Baumann (reception)", "", "Call back: blood test results",
            """
            Mrs Meier called at 08:40 asking whether her blood test results from last week are back. She has no e-mail. Please call back on 044 380 55 21 before noon; her daughter Ruth may pick up.
            """);

        await Add(today.AddHours(9).AddMinutes(5), "Email", "Sophie Dubois", "sophie.dubois@example.ch", "Need to move my appointment",
            """
            Hi,

            I have an appointment with Dr Rossi in the next few days but my work shifts have changed and I can't make it. Could I move it to any afternoon after 3pm next week?

            Thanks a lot,
            Sophie
            """);

        await Add(today.AddHours(9).AddMinutes(31), "Email", "James O'Connor", "james.oconnor@example.com", "Medical certificate for employer",
            """
            Dear team,

            I saw Dr Rossi last week and was told to stay off work. My employer, Helvetia Logistics AG, now needs a medical certificate covering Monday to Friday of last week.

            Please post it to me at Zollikerstrasse 8, 8008 Zürich. My AHV number is 756.5512.8840.23 if you need it for the form.

            Best regards,
            James O'Connor
            """);

        await Add(today.AddDays(-1).AddHours(16).AddMinutes(20), "Email", "Thomas Brunner", "t.brunner@example.org", "Registering as new patients",
            """
            Hello,

            My family and I have just moved to Zürich (Forchstrasse 120) and would like to register with your practice. We are two adults and one child – my wife Laura and our son Elias, who is 6.

            What do you need from us, and is there a form? You can call me on +41 76 111 22 33.

            Thank you,
            Thomas Brunner
            """);

        await Add(today.AddDays(-1).AddHours(14).AddMinutes(2), "Email", "Daniel Frei", "daniel.frei@example.ch", "Complaint about my visit on Monday",
            """
            To the practice manager,

            I want to make a formal complaint. On Monday I waited 50 minutes past my appointment time without anyone telling me why, and when I asked at the desk I was told to "sit down and wait like everyone else". I found this rude and unacceptable.

            I have been a patient for over ten years and expect better. I would like an explanation.

            Daniel Frei
            """);

        await Add(today.AddDays(-1).AddHours(11).AddMinutes(47), "Email", "Priya Nair", "priya.nair@example.com", "Referral to dermatology – any news?",
            """
            Hello,

            Dr Rossi referred me to the dermatology department at the University Hospital about six weeks ago and I still haven't received an appointment. Could you check whether the referral was sent and chase it for me?

            Thank you,
            Priya Nair
            Tel. 078 720 36 84
            """);

        await Add(today.AddDays(-2).AddHours(10).AddMinutes(15), "Letter", "Alpina Health Insurance, Claims", "claims@alpina-insurance.example", "Invoice query – insured person Reto Zimmermann",
            """
            Dear Sir or Madam,

            We refer to your invoice no. 2026-08841 for our insured person Reto Zimmermann, born 21.08.1963, insurance number 80756000123456789.

            The invoice lists two consultations on the same day. Please confirm whether this is correct or send a corrected invoice. Our reference: CL-448201.

            Yours faithfully,
            Claims department
            Alpina Health Insurance
            """);

        await db.SaveChangesAsync();

        var hans = await db.Patients.FirstOrDefaultAsync(p => p.ExternalId == "P1004");
        var chiara = await db.Patients.FirstOrDefaultAsync(p => p.ExternalId == "P1009");
        var d = DateOnly.FromDateTime(today);
        db.Tasks.AddRange(
            new TaskItem { Title = "Order flu vaccine stock for December clinics", Assignee = "Petra Baumann", Priority = "Normal", DueDate = d.AddDays(2), CreatedAt = DateTime.Now, Notes = "Check fridge capacity first." },
            new TaskItem { Title = "Follow up missed appointment", Assignee = "Reception", Priority = "Normal", DueDate = d, Patient = chiara, CreatedAt = DateTime.Now, Notes = "Did not attend yesterday 10:20. Send the missed-appointment letter if no answer by phone." },
            new TaskItem { Title = "Send annual review invitation", Assignee = "Nadine Favre", Priority = "Low", DueDate = d.AddDays(-1), Patient = hans, CreatedAt = DateTime.Now },
            new TaskItem { Title = "Update holiday opening hours on answerphone", Assignee = "Thomas Egli", Priority = "High", DueDate = d.AddDays(5), CreatedAt = DateTime.Now });
        await db.SaveChangesAsync();
    }
}

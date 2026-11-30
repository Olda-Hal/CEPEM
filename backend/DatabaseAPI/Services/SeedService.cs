using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using DatabaseAPI.Data;
using DatabaseAPI.DatabaseModels;
using DatabaseAPI.Utils;

namespace DatabaseAPI.Services
{
    public interface ISeedService
    {
        Task SeedAsync();
    }

    public class SeedService : ISeedService
    {
        private readonly DatabaseContext _context;
        private readonly ILogger<SeedService> _logger;
        private readonly IHostEnvironment _env;

        public SeedService(DatabaseContext context, ILogger<SeedService> logger, IHostEnvironment env)
        {
            _context = context;
            _logger = logger;
            _env = env;
        }

        public async Task SeedAsync()
        {
            try
            {
                await SeedRolesAsync();
                await SeedAdminUserAsync();
                await SeedPermissionsAsync();
                await BackfillEmployeeRolesAsync();
                await SeedIntakeFormEventTypeAsync();
                await SeedCommunicationTemplatesAsync();
                if (_env.IsDevelopment())
                {
                    await SeedDemoDataAsync();
                }
                await _context.SaveChangesAsync();
                _logger.LogInformation("Database seeded successfully.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred during database seeding");
                throw;
            }
        }

        private async Task SeedRolesAsync()
        {
            await EnsureRoleExistsAsync("SysAdmin");
            // "Admin" is a full-access operator without the system-only area
            // (role management, tests, audit log, permissions). From /admin it
            // opens the operational overview, GDPR and communication templates.
            await EnsureRoleExistsAsync("Admin");
            await EnsureRoleExistsAsync("Examiner");
            await EnsureRoleExistsAsync("Doctor");
            await EnsureRoleExistsAsync("Center Admin");
            await EnsureRoleExistsAsync("Country Admin");
            await EnsureRoleExistsAsync("Digitiser");

            // The evaluating doctor lands on Vyhodnocování; center admins land
            // on the administration hub (they have no patient agenda). Admins
            // may still override both from the role editor.
            await EnsureRoleDefaultPathAsync("Doctor", "/vyhodnocovani");
            await EnsureRoleDefaultPathAsync("Center Admin", "/administration");
        }

        /// <summary>
        /// Sets a role's landing page only when it has not been configured
        /// yet, so an administrator's explicit choice is never overwritten.
        /// </summary>
        private async Task EnsureRoleDefaultPathAsync(string roleName, string defaultPath)
        {
            var role = await GetRoleByNameAsync(roleName);
            if (role != null && string.IsNullOrWhiteSpace(role.DefaultPath))
            {
                role.DefaultPath = defaultPath;
                await _context.SaveChangesAsync();
            }
        }

        private async Task EnsureRoleExistsAsync(string roleName)
        {
            var existingRole = await _context.Roles
                .Include(r => r.NameTranslation)
                .FirstOrDefaultAsync(r => r.NameTranslation != null && r.NameTranslation.EN == roleName);

            if (existingRole != null)
            {
                return;
            }

            var translation = new Translation
            {
                EN = roleName,
                CS = roleName
            };
            _context.Translations.Add(translation);
            await _context.SaveChangesAsync();

            _context.Roles.Add(new Role { NameTranslationId = translation.Id });
            await _context.SaveChangesAsync();

            _logger.LogInformation("{RoleName} role created.", roleName);
        }

        private async Task<Role?> GetRoleByNameAsync(string roleName)
        {
            return await _context.Roles
                .Include(r => r.NameTranslation)
                .FirstOrDefaultAsync(r => r.NameTranslation != null && r.NameTranslation.EN == roleName);
        }

        private async Task SeedAdminUserAsync()
        {
            // Check if admin already exists
            var existingAdmin = await _context.Employees
                .Include(e => e.Person)
                .ThenInclude(p => p.UserRoles)
                .ThenInclude(ur => ur.Role)
                    .ThenInclude(r => r.NameTranslation)
                .AnyAsync(e => e.Person.UserRoles.Any(ur => ur.Role.NameTranslation != null && ur.Role.NameTranslation.EN == "SysAdmin"));

            if (existingAdmin)
            {
                _logger.LogInformation("SysAdmin user already exists, skipping creation.");
                return;
            }

            // Get SysAdmin role
            var adminRole = await _context.Roles
                .Include(r => r.NameTranslation)
                .FirstAsync(r => r.NameTranslation != null && r.NameTranslation.EN == "SysAdmin");

            // Create Person for admin
            var adminPerson = new Person
            {
                FirstName = "Admin",
                LastName = "User",
                UID = Guid.NewGuid().ToString(),
                Active = true,
                Gender = "M",
                CreatedAt = DateTime.UtcNow
            };

            _context.Persons.Add(adminPerson);
            await _context.SaveChangesAsync(); // Save to get PersonId

            // Create Contact with email and phone for admin
            var adminContact = new Contact();
            _context.Contacts.Add(adminContact);
            await _context.SaveChangesAsync();
            _context.ContactEmails.Add(new ContactEmail { ContactId = adminContact.Id, Email = "admin@cepem.local" });
            _context.ContactPhoneNumbers.Add(new ContactPhoneNumber { ContactId = adminContact.Id, PhoneNumber = "+420000000000" });
            _context.ContactToObjects.Add(new ContactToObject
            {
                ContactId = adminContact.Id,
                ObjectId = adminPerson.Id,
                ObjectType = ContactObjectType.Person,
                PersonId = adminPerson.Id
            });
            await _context.SaveChangesAsync();

            // Create Employee for admin
            var password = Environment.GetEnvironmentVariable("ADMIN_INITIAL_PASSWORD");
            if (string.IsNullOrWhiteSpace(password))
            {
                _logger.LogWarning(
                    "No SysAdmin user exists and ADMIN_INITIAL_PASSWORD is not set - skipping admin creation. " +
                    "Set ADMIN_INITIAL_PASSWORD and restart to create the initial admin account.");
                return;
            }
            var passwordHash = BCrypt.Net.BCrypt.HashPassword(password);

            // Production keeps the forced first-login password change. CI/E2E
            // can opt out with ADMIN_PASSWORD_CHANGE_REQUIRED=false.
            var requirePasswordChange = !string.Equals(
                Environment.GetEnvironmentVariable("ADMIN_PASSWORD_CHANGE_REQUIRED"),
                "false",
                StringComparison.OrdinalIgnoreCase);

            var adminEmployee = new Employee
            {
                PersonId = adminPerson.Id,
                PasswordHash = passwordHash,
                Salt = "", // BCrypt doesn't need separate salt
                PasswordExpiration = requirePasswordChange
                    ? new DateTime(2000, 1, 1)
                    : DateTime.UtcNow.AddDays(90),
                LastLoginAt = null
            };

            _context.Employees.Add(adminEmployee);
            await _context.SaveChangesAsync(); // Save to get EmployeeId

            // Create UserRole to assign Administrator role to the person
            var userRole = new UserRole
            {
                UserId = adminPerson.Id,
                RoleId = adminRole.Id
            };

            _context.UserRoles.Add(userRole);

            _logger.LogInformation("SysAdmin user created with email: {Email}. Change this password after first login.",
                "admin@cepem.local");
        }

        /// <summary>
        /// Development-only demo records (one hospital, one patient) so that a
        /// fresh database is immediately usable — including E2E tests that
        /// assert a patient's detail or create reservation slots. Production
        /// databases never get demo rows.
        /// </summary>
        private async Task SeedDemoDataAsync()
        {
            var hospital = await _context.Hospitals
                .FirstOrDefaultAsync(h => h.Name == "Demo zdravotnické středisko");
            if (hospital == null)
            {
                hospital = new Hospital
                {
                    Name = "Demo zdravotnické středisko",
                    Active = true
                };
                _context.Hospitals.Add(hospital);
                await _context.SaveChangesAsync();
                _logger.LogInformation("Demo hospital created.");
            }

            // Make the public booking page usable on a fresh development DB:
            // a few examination types, linked to the demo hospital, plus some
            // future slots.
            await SeedDemoExaminationTypesAsync(hospital);
            await SeedDemoReservationSlotsAsync(hospital);

            const string demoPatientUid = "DEMO-P-0001";
            var exists = await _context.Persons.AnyAsync(p => p.UID == demoPatientUid);
            if (exists)
            {
                return;
            }

            var adminEmployee = await _context.Employees
                .OrderBy(e => e.Id)
                .FirstOrDefaultAsync();

            var person = new Person
            {
                FirstName = "Demo",
                LastName = "Pacient",
                UID = demoPatientUid,
                Active = true,
                Gender = "M",
                CountryCode = Patient.DefaultCountryCode,
                CreatedAt = DateTime.UtcNow
            };
            _context.Persons.Add(person);
            await _context.SaveChangesAsync();

            var contact = new Contact();
            _context.Contacts.Add(contact);
            await _context.SaveChangesAsync();
            _context.ContactEmails.Add(new ContactEmail { ContactId = contact.Id, Email = "demo.pacient@cepem.local" });
            _context.ContactToObjects.Add(new ContactToObject
            {
                ContactId = contact.Id,
                ObjectId = person.Id,
                ObjectType = ContactObjectType.Person,
                PersonId = person.Id
            });
            await _context.SaveChangesAsync();

            _context.Patients.Add(new Patient
            {
                PersonId = person.Id,
                BirthDate = new DateTime(1980, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                InsuranceNumber = 1234567890,
                CountryCode = Patient.DefaultCountryCode,
                HomeHospitalId = hospital.Id,
                CreatedByEmployeeId = adminEmployee?.Id
            });
            await _context.SaveChangesAsync();
            _logger.LogInformation("Demo patient created (UID {Uid}).", demoPatientUid);

            // One audit trail entry so the activity log page has a row to show
            if (!await _context.ActivityLogs.AnyAsync(l => l.Action == "demo.seed"))
            {
                _context.ActivityLogs.Add(new ActivityLog
                {
                    Timestamp = DateTime.UtcNow,
                    Service = "DatabaseAPI",
                    Action = "demo.seed",
                    Method = "GET",
                    StatusCode = 200,
                    EmployeeId = adminEmployee?.Id,
                    EmployeeEmail = adminEmployee != null ? "admin@cepem.local" : null,
                    Details = "Demo record created by the development seeder."
                });
                await _context.SaveChangesAsync();
            }

            // Demo Vyhodnocování cases bound to the demo patient (idempotent by title)
            await SeedDemoEvaluationsAsync(hospital, adminEmployee);
        }

        private static readonly (string En, string Cs, string Nl)[] DemoExaminationTypes =
        {
            ("Consultation", "Konzultace", "Consult"),
            ("Preventive check", "Preventivní prohlídka", "Preventief onderzoek"),
            ("Ultrasound", "Ultrazvuk", "Echografie")
        };

        private async Task SeedDemoExaminationTypesAsync(Hospital hospital)
        {
            foreach (var definition in DemoExaminationTypes)
            {
                var type = await _context.ExaminationTypes
                    .Include(entry => entry.NameTranslation)
                    .FirstOrDefaultAsync(entry =>
                        entry.NameTranslation != null && entry.NameTranslation.EN == definition.En);

                if (type == null)
                {
                    var translation = new Translation
                    {
                        EN = definition.En,
                        CS = definition.Cs,
                        NL = definition.Nl
                    };
                    _context.Translations.Add(translation);
                    await _context.SaveChangesAsync();

                    type = new ExaminationType { NameTranslationId = translation.Id };
                    _context.ExaminationTypes.Add(type);
                    await _context.SaveChangesAsync();
                }

                var linked = await _context.HospitalExaminationTypes.AnyAsync(link =>
                    link.HospitalId == hospital.Id && link.ExaminationTypeId == type.Id);
                if (!linked)
                {
                    _context.HospitalExaminationTypes.Add(new HospitalExaminationType
                    {
                        HospitalId = hospital.Id,
                        ExaminationTypeId = type.Id
                    });
                }
            }

            await _context.SaveChangesAsync();
        }

        private async Task SeedDemoReservationSlotsAsync(Hospital hospital)
        {
            var now = DateTime.UtcNow;
            var hasFutureSlots = await _context.ReservationSlots.AnyAsync(slot =>
                slot.HospitalId == hospital.Id &&
                slot.Status == SlotStatus.Available &&
                slot.StartDateTime > now);
            if (hasFutureSlots)
            {
                return;
            }

            var countryCode = CountryScopeMapper.ToCountryCode(hospital.CountryScopeId) ?? "CZ";
            var today = DateOnly.FromDateTime(
                TimeZoneInfo.ConvertTimeFromUtc(now, SlotTime.ResolveZone(countryCode)));

            for (var offset = 1; offset <= 5; offset++)
            {
                var day = today.AddDays(offset);
                for (var hour = 8; hour < 12; hour++)
                {
                    var startUtc = SlotTime.LocalToUtc(day.ToDateTime(new TimeOnly(hour, 0)), countryCode);
                    var exists = await _context.ReservationSlots.AnyAsync(slot =>
                        slot.HospitalId == hospital.Id && slot.StartDateTime == startUtc);
                    if (exists)
                    {
                        continue;
                    }

                    _context.ReservationSlots.Add(new ReservationSlot
                    {
                        HospitalId = hospital.Id,
                        StartDateTime = startUtc,
                        EndDateTime = startUtc.AddMinutes(30),
                        Status = SlotStatus.Available,
                        CountryCode = countryCode,
                        PublicNote = "Demo termín"
                    });
                }
            }

            await _context.SaveChangesAsync();
        }

        private async Task SeedDemoEvaluationsAsync(Hospital hospital, Employee? adminEmployee)
        {
            var patient = await _context.Patients
                .Include(p => p.Person)
                .FirstOrDefaultAsync(p => p.Person!.UID == "DEMO-P-0001");

            var demoCases = new (string Title, string ImageKey)[]
            {
                ("RTG hrudníku", "chest"),
                ("RTG levé ruky", "hand")
            };

            foreach (var (title, imageKey) in demoCases)
            {
                if (await _context.EvaluationCases.AnyAsync(c => c.Title == title && c.PatientId == (patient != null ? patient.Id : (int?)null)))
                {
                    continue;
                }

                _context.EvaluationCases.Add(new EvaluationCase
                {
                    PatientId = patient?.Id,
                    Title = title,
                    ImageKey = imageKey,
                    CreatedAtUtc = DateTime.UtcNow
                });
            }
            await _context.SaveChangesAsync();
        }

        private async Task SeedIntakeFormEventTypeAsync()
        {
            var intakeType = await _context.EventTypes
                .Include(et => et.NameTranslation)
                .FirstOrDefaultAsync(et => et.NameTranslation != null &&
                    (et.NameTranslation.EN == "Intake Form" ||
                     et.NameTranslation.CS == "Vstupni Formular" ||
                     et.NameTranslation.CS == "Vstupní Formulář"));

            if (intakeType != null)
            {
                return;
            }

            var translation = new Translation
            {
                EN = "Intake Form",
                CS = "Vstupni Formular"
            };

            _context.Translations.Add(translation);
            await _context.SaveChangesAsync();

            _context.EventTypes.Add(new EventType
            {
                NameTranslationId = translation.Id
            });

            await _context.SaveChangesAsync();
            _logger.LogInformation("Intake Form event type created.");
        }

        // Permission catalog: codes are referenced by [RequirePermission] attributes
        // in HealthcareAPI controllers and granted to roles below.
        private static readonly (string Code, string Description)[] PermissionCatalog =
        {
            ("dashboard.read", "View own employee profile and dashboard statistics"),
            ("uid.read", "Look up the next available patient UID"),
            ("patients.read", "View and search patients, including photos"),
            ("patients.write", "Create patients and edit patient data/comments"),
            ("patients.photo.write", "Upload patient photos"),
            ("patients.documents.read", "View and download patient documents"),
            ("patients.documents.write", "Upload and delete patient documents"),
            ("patients.export", "Export the patient list as CSV"),
            ("events.read", "View event options (types, symptoms, drugs, ...)"),
            ("events.write", "Record patient events"),
            ("examinations.read", "View examinations"),
            ("examinations.export", "Export examinations"),
            ("examinations.documents.read", "View and download examination documents"),
            ("examinations.documents.write", "Upload and delete examination documents"),
            ("hospitals.read", "View hospitals"),
            ("hospitals.write", "Create, update and deactivate hospitals"),
            ("examinationtypes.read", "View examination types"),
            ("examinationtypes.write", "Manage hospital examination type assignments"),
            ("examinationtypes.manage", "Create, update and delete examination types"),
            ("examinationrooms.read", "View examination rooms"),
            ("examinationrooms.write", "Create, update and delete examination rooms"),
            ("doctorexaminationrooms.read", "View doctor examination room assignments"),
            ("doctorexaminationrooms.write", "Assign and remove doctor examination rooms"),
            ("reservations.read", "View reservation slots"),
            ("reservations.write", "Create, update, block, confirm and release reservation slots"),
            ("employees.read", "View employee and role lists"),
            ("employees.create", "Create employees"),
            ("employees.manage", "Update and deactivate employees"),
            ("roles.manage", "Create roles and manage role permissions"),
            ("permissions.manage", "Manage permissions and per-employee permission overrides"),
            ("settings.read", "View application settings"),
            ("settings.write", "Change application settings"),
            ("tests.read", "View the test results dashboard"),
            ("audit.read", "View the activity audit log"),
            ("evaluations.read", "View evaluation cases (Vyhodnocování)"),
            ("evaluations.write", "Evaluate cases and write recommendations"),
            ("gdpr.manage", "Export, anonymize and manage patient consents"),
            ("communication.manage", "Browse and edit e-mail/SMS templates and delivery logs"),
            ("intake.digitise", "Read scanned paper intake forms and prefill the digital form")
        };

        /// <summary>
        /// Assigns the baseline "Examiner" role to any employee whose person
        /// has no role at all. Employees created before the role model (or
        /// through creation paths that forgot UserRole rows) ended up unable
        /// to call any permission-gated endpoint — most visibly /api/employees/me
        /// right after login (403).
        /// </summary>
        /// <summary>
        /// Seeds the global wording for every built-in communication template.
        /// Runs only when the template table is empty so administrator edits
        /// and deletions are never overwritten by a restart.
        /// </summary>
        private async Task SeedCommunicationTemplatesAsync()
        {
            if (await _context.CommunicationTemplates.AnyAsync())
            {
                return;
            }

            var templates = new List<CommunicationTemplate>
            {
                new()
                {
                    Code = CommunicationTemplateCodes.PasswordReset,
                    Channel = CommunicationChannels.Email,
                    Language = "cs",
                    ScopeType = CommunicationScopes.Global,
                    ScopeId = 0,
                    Subject = "CEPEM – obnovení hesla",
                    Body = "Dobrý den {{name}},\n\nbyla podána žádost o obnovení hesla k Vašemu účtu CEPEM. Odkaz platí 15 minut:\n\n{{resetUrl}}\n\nPokud jste o změnu nepožádali, tento e-mail ignorujte."
                },
                new()
                {
                    Code = CommunicationTemplateCodes.PasswordReset,
                    Channel = CommunicationChannels.Email,
                    Language = "en",
                    ScopeType = CommunicationScopes.Global,
                    ScopeId = 0,
                    Subject = "CEPEM – password reset",
                    Body = "Hello {{name}},\n\nA password reset was requested for your CEPEM account. The link is valid for 15 minutes:\n\n{{resetUrl}}\n\nIf you did not request this, you can ignore this e-mail."
                },
                new()
                {
                    Code = CommunicationTemplateCodes.PasswordReset,
                    Channel = CommunicationChannels.Email,
                    Language = "nl",
                    ScopeType = CommunicationScopes.Global,
                    ScopeId = 0,
                    Subject = "CEPEM – wachtwoord resetten",
                    Body = "Hallo {{name}},\n\nEr is een wachtwoordreset aangevraagd voor uw CEPEM-account. De link is 15 minuten geldig:\n\n{{resetUrl}}\n\nAls u dit niet heeft aangevraagd, kunt u deze e-mail negeren."
                },
                new()
                {
                    Code = CommunicationTemplateCodes.IntakeReminder,
                    Channel = CommunicationChannels.Email,
                    Language = "cs",
                    ScopeType = CommunicationScopes.Global,
                    ScopeId = 0,
                    Subject = "CEPEM – vyplňte prosím vstupní formulář",
                    Body = "Dobrý den {{patientName}},\n\nVaše návštěva je naplánována na {{date}}. Před návštěvou vyplňte vstupní formulář:\n\n{{link}}\n\nZnámé údaje jsou předvyplněné, upravte jen to, co se změnilo. Odkaz zůstává platný do začátku návštěvy."
                },
                new()
                {
                    Code = CommunicationTemplateCodes.IntakeReminder,
                    Channel = CommunicationChannels.Email,
                    Language = "en",
                    ScopeType = CommunicationScopes.Global,
                    ScopeId = 0,
                    Subject = "CEPEM – please complete your intake form",
                    Body = "Hello {{patientName}},\n\nYour visit is scheduled for {{date}}. Please complete the intake form before the visit:\n\n{{link}}\n\nKnown details are pre-filled; only update what has changed. The link stays valid until the visit starts."
                },
                new()
                {
                    Code = CommunicationTemplateCodes.IntakeReminder,
                    Channel = CommunicationChannels.Email,
                    Language = "nl",
                    ScopeType = CommunicationScopes.Global,
                    ScopeId = 0,
                    Subject = "CEPEM – vul uw intakeformulier in",
                    Body = "Goedendag {{patientName}},\n\nUw bezoek is gepland op {{date}}. Vul vóór het bezoek het intakeformulier in:\n\n{{link}}\n\nBekende gegevens zijn al ingevuld; u hoeft alleen wijzigingen aan te passen. De link blijft geldig tot het begin van het bezoek."
                },
                new()
                {
                    Code = CommunicationTemplateCodes.ReservationConfirmed,
                    Channel = CommunicationChannels.Email,
                    Language = "cs",
                    ScopeType = CommunicationScopes.Global,
                    ScopeId = 0,
                    Subject = "CEPEM – rezervace potvrzena",
                    Body = "Dobrý den {{patientName}},\n\nVaše rezervace v {{clinic}} je potvrzena na {{date}} v {{time}}. Lékař: {{doctor}}.\n\nCEPEM"
                },
                new()
                {
                    Code = CommunicationTemplateCodes.ReservationConfirmed,
                    Channel = CommunicationChannels.Email,
                    Language = "en",
                    ScopeType = CommunicationScopes.Global,
                    ScopeId = 0,
                    Subject = "CEPEM – reservation confirmed",
                    Body = "Hello {{patientName}},\n\nYour reservation at {{clinic}} is confirmed for {{date}} at {{time}}. Doctor: {{doctor}}.\n\nCEPEM"
                },
                new()
                {
                    Code = CommunicationTemplateCodes.ReservationConfirmed,
                    Channel = CommunicationChannels.Email,
                    Language = "nl",
                    ScopeType = CommunicationScopes.Global,
                    ScopeId = 0,
                    Subject = "CEPEM – reservering bevestigd",
                    Body = "Hallo {{patientName}},\n\nUw reservering bij {{clinic}} is bevestigd voor {{date}} om {{time}}. Arts: {{doctor}}.\n\nCEPEM"
                },
                new()
                {
                    Code = CommunicationTemplateCodes.ReservationCancelled,
                    Channel = CommunicationChannels.Email,
                    Language = "cs",
                    ScopeType = CommunicationScopes.Global,
                    ScopeId = 0,
                    Subject = "CEPEM – rezervace zrušena",
                    Body = "Dobrý den {{patientName}},\n\nVaše rezervace v {{clinic}} na {{date}} v {{time}} byla zrušena. V případě potřeby nás prosím kontaktujte.\n\nCEPEM"
                },
                new()
                {
                    Code = CommunicationTemplateCodes.ReservationCancelled,
                    Channel = CommunicationChannels.Email,
                    Language = "en",
                    ScopeType = CommunicationScopes.Global,
                    ScopeId = 0,
                    Subject = "CEPEM – reservation cancelled",
                    Body = "Hello {{patientName}},\n\nYour reservation at {{clinic}} on {{date}} at {{time}} has been cancelled. Please contact us if you need a new appointment.\n\nCEPEM"
                },
                new()
                {
                    Code = CommunicationTemplateCodes.ReservationCancelled,
                    Channel = CommunicationChannels.Email,
                    Language = "nl",
                    ScopeType = CommunicationScopes.Global,
                    ScopeId = 0,
                    Subject = "CEPEM – reservering geannuleerd",
                    Body = "Hallo {{patientName}},\n\nUw reservering bij {{clinic}} op {{date}} om {{time}} is geannuleerd. Neem contact met ons op als u een nieuwe afspraak nodig heeft.\n\nCEPEM"
                },
                new()
                {
                    Code = CommunicationTemplateCodes.AppointmentReminderSms,
                    Channel = CommunicationChannels.Sms,
                    Language = "cs",
                    ScopeType = CommunicationScopes.Global,
                    ScopeId = 0,
                    Subject = null,
                    Body = "Připomínka CEPEM: {{date}} v {{time}}, {{clinic}}. Pokud se nemůžete dostavit, kontaktujte nás."
                },
                new()
                {
                    Code = CommunicationTemplateCodes.AppointmentReminderSms,
                    Channel = CommunicationChannels.Sms,
                    Language = "en",
                    ScopeType = CommunicationScopes.Global,
                    ScopeId = 0,
                    Subject = null,
                    Body = "CEPEM reminder: {{date}} at {{time}}, {{clinic}}. If you cannot attend, please contact us."
                },
                new()
                {
                    Code = CommunicationTemplateCodes.AppointmentReminderSms,
                    Channel = CommunicationChannels.Sms,
                    Language = "nl",
                    ScopeType = CommunicationScopes.Global,
                    ScopeId = 0,
                    Subject = null,
                    Body = "CEPEM-herinnering: {{date}} om {{time}}, {{clinic}}. Neem contact op als u niet kunt komen."
                }
            };

            _context.CommunicationTemplates.AddRange(templates);
            await _context.SaveChangesAsync();
            _logger.LogInformation("Seeded {Count} communication templates.", templates.Count);
        }

        private async Task BackfillEmployeeRolesAsync()
        {
            var baselineRole = await GetRoleByNameAsync("Examiner");
            if (baselineRole == null)
            {
                return;
            }

            var orphanedEmployees = await _context.Employees
                .Include(e => e.Person)
                .Where(e => !e.Person.UserRoles.Any())
                .ToListAsync();

            foreach (var employee in orphanedEmployees)
            {
                _context.UserRoles.Add(new UserRole
                {
                    UserId = employee.PersonId,
                    RoleId = baselineRole.Id
                });
                _logger.LogWarning(
                    "Employee {EmployeeId} ({FirstName} {LastName}) had no role - assigned baseline role Examiner.",
                    employee.Id, employee.Person.FirstName, employee.Person.LastName);
            }

            if (orphanedEmployees.Count > 0)
            {
                await _context.SaveChangesAsync();
            }
        }

        private async Task SeedPermissionsAsync()
        {
            foreach (var (code, description) in PermissionCatalog)
            {
                var existing = await _context.Permissions.FirstOrDefaultAsync(p => p.Code == code);
                if (existing == null)
                {
                    _context.Permissions.Add(new Permission { Code = code, Description = description });
                }
                else if (existing.Description != description)
                {
                    existing.Description = description;
                }
            }
            await _context.SaveChangesAsync();

            await SeedRoleGrantsAsync("SysAdmin", PermissionCatalog.Select(p => p.Code).ToArray());

            // Admin: everything except the system-only administration area.
            // GDPR and communication stay available because they are part of
            // the operator's /admin hub; the audit log is intentionally not.
            string[] adminOnlyPermissions =
            {
                "tests.read", "audit.read", "roles.manage", "permissions.manage"
            };
            await SeedRoleGrantsAsync(
                "Admin",
                PermissionCatalog
                    .Select(p => p.Code)
                    .Where(code => !adminOnlyPermissions.Contains(code))
                    .ToArray());
            await RevokeRoleGrantsAsync("Admin", adminOnlyPermissions);
            // Examiner works only with the patient agenda (no employee or
            // evaluation administration).
            await SeedRoleGrantsAsync("Examiner", new[]
            {
                "dashboard.read", "uid.read",
                "patients.read", "patients.write", "patients.photo.write",
                "patients.documents.read", "patients.documents.write",
                "events.read", "events.write",
                "examinations.read", "examinations.export", "examinations.documents.write"
            });
            // Doctor evaluates (Vyhodnocování) and has no patient agenda.
            await SeedRoleGrantsAsync("Doctor", new[]
            {
                "dashboard.read", "hospitals.read",
                "evaluations.read", "evaluations.write"
            });
            // Digitiser turns scanned paper forms into patient records. The
            // SPA only exposes the PDF upload to this role.
            await SeedRoleGrantsAsync("Digitiser", new[]
            {
                "dashboard.read", "uid.read",
                "patients.read", "patients.write", "patients.photo.write",
                "patients.documents.read", "patients.documents.write",
                "events.read", "events.write",
                "intake.digitise"
            });
            await SeedRoleGrantsAsync("Center Admin", new[]
            {
                "dashboard.read", "uid.read",
                "employees.read", "employees.create", "employees.manage",
                // Center admins have the same patient agenda as country admins
                // except for cross-center administration.
                "patients.read", "patients.write", "patients.photo.write",
                "patients.documents.read", "patients.documents.write",
                "patients.export",
                "events.read", "events.write",
                "hospitals.read", "hospitals.write",
                // Centre admins need the centre's type list to book slots.
                "examinationtypes.read",
                "examinationrooms.read", "examinationrooms.write",
                "reservations.read", "reservations.write",
                "examinations.read", "examinations.export"
            });
            await SeedRoleGrantsAsync("Country Admin", new[]
            {
                "dashboard.read", "uid.read",
                "employees.read", "employees.create", "employees.manage",
                "patients.read", "patients.write", "patients.photo.write",
                "patients.documents.read", "patients.documents.write",
                "patients.export",
                "events.read", "events.write",
                "hospitals.read", "hospitals.write",
                "examinationtypes.read", "examinationtypes.write",
                "examinationrooms.read", "examinationrooms.write",
                "doctorexaminationrooms.read", "doctorexaminationrooms.write",
                "reservations.read", "reservations.write",
                "examinations.read", "examinations.export",
                "evaluations.read", "evaluations.write"
            });

            // Role grants are additive by design (to preserve manual grants),
            // so permissions that moved out of a role must be revoked here.
            await RevokeRoleGrantsAsync("Examiner", new[] { "employees.read", "employees.create" });
            await RevokeRoleGrantsAsync("Doctor", new[]
            {
                "patients.read", "patients.documents.read",
                "examinations.read", "examinations.export", "examinations.documents.read"
            });
        }

        /// <summary>
        /// Removes role-level grants that are no longer part of a role's
        /// intended permission set. Employee-level overrides are untouched.
        /// </summary>
        private async Task RevokeRoleGrantsAsync(string roleName, string[] permissionCodes)
        {
            var role = await GetRoleByNameAsync(roleName);
            if (role == null)
            {
                return;
            }

            var grants = await _context.RolePermissions
                .Where(rp => rp.RoleId == role.Id &&
                    rp.Permission != null && permissionCodes.Contains(rp.Permission.Code))
                .ToListAsync();

            if (grants.Count > 0)
            {
                _context.RolePermissions.RemoveRange(grants);
                await _context.SaveChangesAsync();
            }
        }

        private async Task SeedRoleGrantsAsync(string roleName, string[] permissionCodes)
        {
            var role = await GetRoleByNameAsync(roleName);
            if (role == null)
            {
                _logger.LogWarning("Role {RoleName} not found, skipping permission grants.", roleName);
                return;
            }

            var permissions = await _context.Permissions
                .Where(p => permissionCodes.Contains(p.Code))
                .ToListAsync();

            var existingGrants = await _context.RolePermissions
                .Where(rp => rp.RoleId == role.Id)
                .ToListAsync();
            var existingByPermission = existingGrants.ToDictionary(rp => rp.PermissionId);

            foreach (var permission in permissions)
            {
                if (!existingByPermission.ContainsKey(permission.Id))
                {
                    _context.RolePermissions.Add(new RolePermission
                    {
                        RoleId = role.Id,
                        PermissionId = permission.Id,
                        Effect = "Allow"
                    });
                }
            }
            await _context.SaveChangesAsync();
        }
    }
}

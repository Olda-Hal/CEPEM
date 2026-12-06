using Microsoft.EntityFrameworkCore;
using DatabaseAPI.DatabaseModels;

namespace DatabaseAPI.Data;

public class DatabaseContext : DbContext
{
    public DatabaseContext(DbContextOptions<DatabaseContext> options) : base(options)
    {
    }

    // Core entities
    public DbSet<Person> Persons { get; set; }
    public DbSet<Patient> Patients { get; set; }
    public DbSet<Visit> Visits { get; set; }
    public DbSet<VisitDocument> VisitDocuments { get; set; }
    public DbSet<Employee> Employees { get; set; }
    public DbSet<Comment> Comments { get; set; }
    public DbSet<Role> Roles { get; set; }
    public DbSet<UserRole> UserRoles { get; set; }
    public DbSet<Permission> Permissions { get; set; }
    public DbSet<RolePermission> RolePermissions { get; set; }
    public DbSet<EmployeePermission> EmployeePermissions { get; set; }
    
    // Event related entities
    public DbSet<Event> Events { get; set; }
    public DbSet<EventType> EventTypes { get; set; }
    
    // Drug related entities
    public DbSet<Drug> Drugs { get; set; }
    public DbSet<DrugCategory> DrugCategories { get; set; }
    public DbSet<DrugToDrugCategory> DrugToDrugCategories { get; set; }
    public DbSet<DrugUse> DrugUses { get; set; }
    
    // Medical entities
    public DbSet<ExaminationType> ExaminationTypes { get; set; }
    public DbSet<Examination> Examinations { get; set; }
    public DbSet<Symptom> Symptoms { get; set; }
    public DbSet<PatientSymptom> PatientSymptoms { get; set; }
    public DbSet<Pregnancy> Pregnancies { get; set; }
    public DbSet<InjuryType> InjuryTypes { get; set; }
    public DbSet<Injury> Injuries { get; set; }
    public DbSet<VaccineType> VaccineTypes { get; set; }
    public DbSet<Vaccine> Vaccines { get; set; }
    
    // History entities
    public DbSet<FirstNameHistory> FirstNameHistories { get; set; }
    public DbSet<LastNameHistory> LastNameHistories { get; set; }
    public DbSet<EmailHistory> EmailHistories { get; set; }
    public DbSet<PhoneNumberHistory> PhoneNumberHistories { get; set; }
    
    // Hospital entities
    public DbSet<Hospital> Hospitals { get; set; }
    public DbSet<Equipment> Equipment { get; set; }
    public DbSet<HospitalEquipment> HospitalEquipment { get; set; }
    public DbSet<HospitalEmployee> HospitalEmployees { get; set; }
    public DbSet<HospitalExaminationType> HospitalExaminationTypes { get; set; }
    public DbSet<Appointment> Appointments { get; set; }
    
    // System entities
    public DbSet<ActivityLog> ActivityLogs { get; set; }
    public DbSet<PasswordResetToken> PasswordResetTokens { get; set; }
    public DbSet<EvaluationCase> EvaluationCases { get; set; }
    public DbSet<EvaluationReview> EvaluationReviews { get; set; }
    
    // Translation entities
    public DbSet<Translation> Translations { get; set; }

    // Form submission entities
    public DbSet<FormSubmission> FormSubmissions { get; set; }
    public DbSet<FormSubmissionMedication> FormSubmissionMedications { get; set; }
    public DbSet<FormSubmissionLifestyle> FormSubmissionLifestyles { get; set; }
    public DbSet<FormSubmissionReproductiveHealth> FormSubmissionReproductiveHealths { get; set; }
    public DbSet<FormSubmissionConsent> FormSubmissionConsents { get; set; }
    public DbSet<SicknessHistory> SicknessHistories { get; set; }
    public DbSet<IntakeChangeRequest> IntakeChangeRequests { get; set; }

    // Contact entities
    public DbSet<Contact> Contacts { get; set; }
    public DbSet<ContactPhoneNumber> ContactPhoneNumbers { get; set; }
    public DbSet<ContactEmail> ContactEmails { get; set; }
    public DbSet<ContactToObject> ContactToObjects { get; set; }

    // Address entities
    public DbSet<Address> Addresses { get; set; }

    // Document entities
    public DbSet<PatientDocument> PatientDocuments { get; set; }
    public DbSet<ExaminationDocument> ExaminationDocuments { get; set; }
    
    // Reservation related entities
    public DbSet<ExaminationRoom> ExaminationRooms { get; set; }
    public DbSet<DoctorExaminationRoom> DoctorExaminationRooms { get; set; }
    public DbSet<Reservation> Reservations { get; set; }
    public DbSet<ReservationSlot> ReservationSlots { get; set; }
    public DbSet<ReservationSlotExaminationType> ReservationSlotExaminationTypes { get; set; }
    public DbSet<IntakeFormLink> IntakeFormLinks { get; set; }
    public DbSet<EmailLog> EmailLogs { get; set; }
    public DbSet<SavedView> SavedViews { get; set; }
    public DbSet<ConsentTemplate> ConsentTemplates { get; set; }
    public DbSet<PatientConsent> PatientConsents { get; set; }
    public DbSet<GdprRequest> GdprRequests { get; set; }
    public DbSet<CommunicationTemplate> CommunicationTemplates { get; set; }
    public DbSet<SmsLog> SmsLogs { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        
        // Configure relationships and constraints
        ConfigurePersonRelationships(modelBuilder);
        ConfigureEventRelationships(modelBuilder);
        ConfigureDrugRelationships(modelBuilder);
        ConfigureMedicalRelationships(modelBuilder);
        ConfigureHistoryRelationships(modelBuilder);
        ConfigureHospitalRelationships(modelBuilder);
        ConfigureReservationRelationships(modelBuilder);
        ConfigureContactRelationships(modelBuilder);
        ConfigureAddressRelationships(modelBuilder);
        ConfigureTranslationRelationships(modelBuilder);
        ConfigureFormSubmissionRelationships(modelBuilder);
        ConfigurePermissionsRelationships(modelBuilder);
    }
    
    private void ConfigurePersonRelationships(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Person>()
            .Property(person => person.CountryCode)
            .HasMaxLength(2)
            .HasDefaultValue(Person.DefaultCountryCode);

        // UID must be unique across all persons; the migration backfills
        // legacy empty-string values before creating the index
        modelBuilder.Entity<Person>()
            .HasIndex(person => person.UID)
            .IsUnique();

        // Person -> Patient (1:0..1)
        modelBuilder.Entity<Patient>()
            .HasOne(p => p.Person)
            .WithOne(p => p.Patient)
            .HasForeignKey<Patient>(p => p.PersonId);
            
        // Person -> Employee (1:0..1)
        modelBuilder.Entity<Employee>()
            .HasOne(e => e.Person)
            .WithOne(p => p.Employee)
            .HasForeignKey<Employee>(e => e.PersonId);
            
        // Person -> Comment (optional)
        modelBuilder.Entity<Person>()
            .HasOne(p => p.Comment)
            .WithMany(c => c.Persons)
            .HasForeignKey(p => p.CommentId);
            
        // Patient -> Comment (optional)
        modelBuilder.Entity<Patient>()
            .HasOne(p => p.Comment)
            .WithMany(c => c.Patients)
            .HasForeignKey(p => p.CommentId);

        // Patient -> HomeHospital (optional; assigned from creator's center)
        modelBuilder.Entity<Patient>()
            .HasOne(p => p.HomeHospital)
            .WithMany()
            .HasForeignKey(p => p.HomeHospitalId)
            .OnDelete(DeleteBehavior.Restrict);

        // Patient -> Visit (1:many); Visit -> VisitDocument (1:many)
        modelBuilder.Entity<Visit>()
            .HasOne(v => v.Patient)
            .WithMany()
            .HasForeignKey(v => v.PatientId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Visit>()
            .HasOne(v => v.SourceEvent)
            .WithMany()
            .HasForeignKey(v => v.SourceEventId)
            .OnDelete(DeleteBehavior.SetNull);

        // A confirmed reservation slot produces at most one visit.
        modelBuilder.Entity<Visit>()
            .HasOne(v => v.ReservationSlot)
            .WithMany()
            .HasForeignKey(v => v.ReservationSlotId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<Visit>()
            .HasIndex(v => v.ReservationSlotId)
            .IsUnique();

        modelBuilder.Entity<VisitDocument>()
            .HasOne(vd => vd.Visit)
            .WithMany(v => v.Documents)
            .HasForeignKey(vd => vd.VisitId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<VisitDocument>()
            .HasOne(vd => vd.PatientDocument)
            .WithMany()
            .HasForeignKey(vd => vd.PatientDocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<VisitDocument>()
            .HasIndex(vd => new { vd.VisitId, vd.PatientDocumentId })
            .IsUnique();

        modelBuilder.Entity<IntakeChangeRequest>()
            .HasOne(change => change.Patient)
            .WithMany()
            .HasForeignKey(change => change.PatientId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<IntakeChangeRequest>()
            .HasOne(change => change.IntakeEvent)
            .WithMany()
            .HasForeignKey(change => change.IntakeEventId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<IntakeChangeRequest>()
            .HasIndex(change => new { change.PatientId, change.Status });

        // Patient -> PatientDocument (1:many)
        modelBuilder.Entity<PatientDocument>()
            .HasOne(pd => pd.Patient)
            .WithMany(p => p.Documents)
            .HasForeignKey(pd => pd.PatientId)
            .OnDelete(DeleteBehavior.Cascade);

        // Evaluation case -> source .tdb document (nullable; document removal
        // must not delete the clinical evaluation).
        modelBuilder.Entity<EvaluationCase>()
            .HasOne(c => c.PatientDocument)
            .WithMany()
            .HasForeignKey(c => c.PatientDocumentId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<EvaluationCase>()
            .HasOne(c => c.Visit)
            .WithMany()
            .HasForeignKey(c => c.VisitId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<EvaluationReview>()
            .HasOne(r => r.EvaluationCase)
            .WithMany(c => c.Reviews)
            .HasForeignKey(r => r.EvaluationCaseId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<EvaluationReview>()
            .HasOne(r => r.Employee)
            .WithMany()
            .HasForeignKey(r => r.EmployeeId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<EvaluationReview>()
            .HasIndex(r => new { r.EvaluationCaseId, r.EmployeeId })
            .IsUnique();
    }
    
    private void ConfigureEventRelationships(ModelBuilder modelBuilder)
    {
        // Event -> Patient
        modelBuilder.Entity<Event>()
            .HasOne(e => e.Patient)
            .WithMany(p => p.Events)
            .HasForeignKey(e => e.PatientId);
            
        // Event -> EventType
        modelBuilder.Entity<Event>()
            .HasOne(e => e.EventType)
            .WithMany(et => et.Events)
            .HasForeignKey(e => e.EventTypeId);
            
        // Event -> Comment (optional)
        modelBuilder.Entity<Event>()
            .HasOne(e => e.Comment)
            .WithMany(c => c.Events)
            .HasForeignKey(e => e.CommentId);
    }
    
    private void ConfigureDrugRelationships(ModelBuilder modelBuilder)
    {
        // DrugUse relationships
        modelBuilder.Entity<DrugUse>()
            .HasOne(du => du.Drug)
            .WithMany(d => d.DrugUses)
            .HasForeignKey(du => du.DrugId);
            
        modelBuilder.Entity<DrugUse>()
            .HasOne(du => du.Event)
            .WithMany(e => e.DrugUses)
            .HasForeignKey(du => du.EventId);
            
        // DrugTranslation relationships
        modelBuilder.Entity<DrugToDrugCategory>()
            .HasOne(dtdc => dtdc.Drug)
            .WithMany(d => d.DrugToDrugCategories)
            .HasForeignKey(dtdc => dtdc.DrugId);
            
        modelBuilder.Entity<DrugToDrugCategory>()
            .HasOne(dtdc => dtdc.Category)
            .WithMany(dc => dc.DrugToDrugCategories)
            .HasForeignKey(dtdc => dtdc.CategoryId);
    }
    
    private void ConfigureMedicalRelationships(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Event>()
            .Property(e => e.CountryCode)
            .HasMaxLength(2)
            .HasDefaultValue(Event.DefaultCountryCode);

        modelBuilder.Entity<Examination>()
            .Property(examination => examination.CountryCode)
            .HasMaxLength(2)
            .HasDefaultValue(Examination.DefaultCountryCode);

        // Deactivated catalogue entries stay in the database for historical
        // examinations/reservations but are hidden from every selection menu.
        modelBuilder.Entity<ExaminationType>()
            .Property(type => type.IsActive)
            .HasDefaultValue(true);

        // ExaminationTypeTranslation relationships
        modelBuilder.Entity<Examination>()
            .HasOne(e => e.ExaminationType)
            .WithMany(et => et.Examinations)
            .HasForeignKey(e => e.ExaminationTypeId);
            
        modelBuilder.Entity<Examination>()
            .HasOne(e => e.Event)
            .WithMany(ev => ev.Examinations)
            .HasForeignKey(e => e.EventId);

        // ExaminationDocument relationships
        modelBuilder.Entity<ExaminationDocument>()
            .HasOne(ed => ed.Examination)
            .WithMany(e => e.Documents)
            .HasForeignKey(ed => ed.ExaminationId)
            .OnDelete(DeleteBehavior.Cascade);
            
        // PatientSymptom relationships
        modelBuilder.Entity<PatientSymptom>()
            .HasOne(ps => ps.Symptom)
            .WithMany(s => s.PatientSymptoms)
            .HasForeignKey(ps => ps.SymptomId);
            
        modelBuilder.Entity<PatientSymptom>()
            .HasOne(ps => ps.Event)
            .WithMany(e => e.PatientSymptoms)
            .HasForeignKey(ps => ps.EventId);
            
        // Pregnancy relationships
        modelBuilder.Entity<Pregnancy>()
            .HasOne(p => p.Event)
            .WithMany(e => e.Pregnancies)
            .HasForeignKey(p => p.EventId);
            
        // Injury relationships
        modelBuilder.Entity<Injury>()
            .HasOne(i => i.InjuryType)
            .WithMany(it => it.Injuries)
            .HasForeignKey(i => i.InjuryTypeId);
            
        modelBuilder.Entity<Injury>()
            .HasOne(i => i.Event)
            .WithMany(e => e.Injuries)
            .HasForeignKey(i => i.EventId);
            
        // Vaccine relationships
        modelBuilder.Entity<Vaccine>()
            .HasOne(v => v.VaccineType)
            .WithMany(vt => vt.Vaccines)
            .HasForeignKey(v => v.VaccineTypeId);
            
        modelBuilder.Entity<Vaccine>()
            .HasOne(v => v.Event)
            .WithMany(e => e.Vaccines)
            .HasForeignKey(v => v.EventId);
    }
    
    private void ConfigureHistoryRelationships(ModelBuilder modelBuilder)
    {
        // History relationships to Person
        modelBuilder.Entity<FirstNameHistory>()
            .HasOne(fnh => fnh.Person)
            .WithMany(p => p.FirstNameHistories)
            .HasForeignKey(fnh => fnh.PersonId);
            
        modelBuilder.Entity<LastNameHistory>()
            .HasOne(lnh => lnh.Person)
            .WithMany(p => p.LastNameHistories)
            .HasForeignKey(lnh => lnh.PersonId);
            
        modelBuilder.Entity<EmailHistory>()
            .HasOne(eh => eh.Person)
            .WithMany(p => p.EmailHistories)
            .HasForeignKey(eh => eh.PersonId);
            
        modelBuilder.Entity<PhoneNumberHistory>()
            .HasOne(pnh => pnh.Person)
            .WithMany(p => p.PhoneNumberHistories)
            .HasForeignKey(pnh => pnh.PersonId);
    }
    
    private void ConfigureHospitalRelationships(ModelBuilder modelBuilder)
    {
        // Hospital self-reference (parent/child)
        modelBuilder.Entity<Hospital>()
            .HasOne(h => h.ParentHospital)
            .WithMany(h => h.ChildHospitals)
            .HasForeignKey(h => h.ParentHospitalId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Hospital>()
            .Property(h => h.CountryScopeId)
            .HasDefaultValue(Hospital.CzechCountryScopeId);

        // HospitalEquipment relationships
        modelBuilder.Entity<HospitalEquipment>()
            .HasOne(he => he.Hospital)
            .WithMany(h => h.HospitalEquipments)
            .HasForeignKey(he => he.HospitalId);
            
        modelBuilder.Entity<HospitalEquipment>()
            .HasOne(he => he.Equipment)
            .WithMany(e => e.HospitalEquipments)
            .HasForeignKey(he => he.EquipmentId);
            
        // HospitalEmployee relationships
        modelBuilder.Entity<HospitalEmployee>()
            .HasOne(he => he.Hospital)
            .WithMany(h => h.HospitalEmployees)
            .HasForeignKey(he => he.HospitalId);
            
        modelBuilder.Entity<HospitalEmployee>()
            .HasOne(he => he.Employee)
            .WithMany(e => e.HospitalEmployees)
            .HasForeignKey(he => he.EmployeeId);
            
        // Appointment relationships
        modelBuilder.Entity<Appointment>()
            .HasOne(a => a.Person)
            .WithMany(p => p.Appointments)
            .HasForeignKey(a => a.PersonId);
            
        modelBuilder.Entity<Appointment>()
            .HasOne(a => a.HospitalEmployee)
            .WithMany(he => he.Appointments)
            .HasForeignKey(a => a.EmployeeId);
            
        modelBuilder.Entity<Appointment>()
            .HasOne(a => a.Equipment)
            .WithMany(e => e.Appointments)
            .HasForeignKey(a => a.EquipmentId);
            
        modelBuilder.Entity<Appointment>()
            .HasOne(a => a.Hospital)
            .WithMany(h => h.Appointments)
            .HasForeignKey(a => a.HospitalId);
            
        // HospitalExaminationType relationships
        modelBuilder.Entity<HospitalExaminationType>()
            .HasOne(het => het.Hospital)
            .WithMany(h => h.HospitalExaminationTypes)
            .HasForeignKey(het => het.HospitalId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<HospitalExaminationType>()
            .HasOne(het => het.ExaminationType)
            .WithMany(et => et.HospitalExaminationTypes)
            .HasForeignKey(het => het.ExaminationTypeId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<HospitalExaminationType>()
            .HasIndex(het => new { het.HospitalId, het.ExaminationTypeId })
            .IsUnique();

        // UserRole relationships
        modelBuilder.Entity<UserRole>()
            .HasOne(ur => ur.User)
            .WithMany(p => p.UserRoles)
            .HasForeignKey(ur => ur.UserId);
            
        modelBuilder.Entity<UserRole>()
            .HasOne(ur => ur.Role)
            .WithMany(r => r.UserRoles)
            .HasForeignKey(ur => ur.RoleId);
    }
    
    private void ConfigureReservationRelationships(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Patient>()
            .Property(patient => patient.CountryCode)
            .HasMaxLength(2)
            .HasDefaultValue(Patient.DefaultCountryCode);

        modelBuilder.Entity<ReservationSlot>()
            .Property(slot => slot.Status)
            .HasConversion<string>()
            .HasMaxLength(20);

        modelBuilder.Entity<ReservationSlot>()
            .Property(slot => slot.CountryCode)
            .HasMaxLength(2)
            .HasDefaultValue(ReservationSlot.DefaultCountryCode);

        // Slot queries always filter by hospital + time range
        modelBuilder.Entity<ReservationSlot>()
            .HasIndex(slot => new { slot.HospitalId, slot.StartDateTime });

        // ExaminationRoom relationships
        modelBuilder.Entity<ExaminationRoom>()
            .HasMany(er => er.DoctorExaminationRooms)
            .WithOne(der => der.ExaminationRoom)
            .HasForeignKey(der => der.ExaminationRoomId);
            
        modelBuilder.Entity<ExaminationRoom>()
            .HasMany(er => er.Reservations)
            .WithOne(r => r.ExaminationRoom)
            .HasForeignKey(r => r.ExaminationRoomId);
            
        // DoctorExaminationRoom relationships
        modelBuilder.Entity<DoctorExaminationRoom>()
            .HasOne(der => der.Doctor)
            .WithMany(e => e.ExaminationRooms)
            .HasForeignKey(der => der.DoctorId);
            
        // Reservation relationships
        modelBuilder.Entity<Reservation>()
            .Property(reservation => reservation.Status)
            .HasConversion<string>()
            .HasMaxLength(20);

        modelBuilder.Entity<Reservation>()
            .HasOne(r => r.Doctor)
            .WithMany(e => e.Reservations)
            .HasForeignKey(r => r.DoctorId);
            
        modelBuilder.Entity<Reservation>()
            .HasOne(r => r.Person)
            .WithMany(p => p.Reservations)
            .HasForeignKey(r => r.PersonId);
            
        modelBuilder.Entity<Reservation>()
            .HasOne(r => r.ExaminationType)
            .WithMany(et => et.Reservations)
            .HasForeignKey(r => r.ExaminationTypeId);

        modelBuilder.Entity<ReservationSlot>()
            .HasOne(rs => rs.Hospital)
            .WithMany()
            .HasForeignKey(rs => rs.HospitalId);

        modelBuilder.Entity<ReservationSlot>()
            .HasOne(rs => rs.Doctor)
            .WithMany()
            .HasForeignKey(rs => rs.DoctorId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<ReservationSlot>()
            .HasOne(rs => rs.Person)
            .WithMany()
            .HasForeignKey(rs => rs.PersonId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<ReservationSlot>()
            .HasOne(rs => rs.ExaminationType)
            .WithMany()
            .HasForeignKey(rs => rs.ExaminationTypeId)
            .OnDelete(DeleteBehavior.SetNull);

        // Per-slot allowed examination types. Restrict on the type side: a
        // type delete must not silently turn a restricted slot into "any type".
        modelBuilder.Entity<ReservationSlot>()
            .HasMany(slot => slot.AllowedExaminationTypes)
            .WithMany()
            .UsingEntity<ReservationSlotExaminationType>(
                join => join
                    .HasOne(link => link.ExaminationType)
                    .WithMany()
                    .HasForeignKey(link => link.ExaminationTypeId)
                    .OnDelete(DeleteBehavior.Restrict),
                join => join
                    .HasOne(link => link.ReservationSlot)
                    .WithMany()
                    .HasForeignKey(link => link.ReservationSlotId)
                    .OnDelete(DeleteBehavior.Cascade),
                join =>
                {
                    join.ToTable("ReservationSlotExaminationTypes");
                    join.HasKey(link => new { link.ReservationSlotId, link.ExaminationTypeId });
                });

        modelBuilder.Entity<IntakeFormLink>()
            .HasOne(l => l.Person)
            .WithMany()
            .HasForeignKey(l => l.PersonId);

        modelBuilder.Entity<IntakeFormLink>()
            .HasOne(l => l.Reservation)
            .WithMany()
            .HasForeignKey(l => l.ReservationId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<IntakeFormLink>()
            .HasOne(l => l.ReservationSlot)
            .WithMany()
            .HasForeignKey(l => l.ReservationSlotId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<IntakeFormLink>()
            .HasOne(l => l.Visit)
            .WithMany()
            .HasForeignKey(l => l.VisitId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<IntakeFormLink>()
            .HasIndex(l => l.TokenHash)
            .IsUnique();

        modelBuilder.Entity<IntakeFormLink>()
            .HasIndex(l => l.ReservationSlotId);

        modelBuilder.Entity<IntakeFormLink>()
            .HasIndex(l => l.VisitId);

        // Audit log: retention deletes by timestamp, the admin list filters by
        // time/method/status. Without the timestamp index every cleanup was a
        // full table scan.
        modelBuilder.Entity<ActivityLog>()
            .HasIndex(log => log.Timestamp);

        modelBuilder.Entity<ActivityLog>()
            .HasIndex(log => new { log.Method, log.StatusCode, log.Timestamp });

        // Admin e-mail log: newest-first listing plus recipient/kind filters.
        modelBuilder.Entity<EmailLog>()
            .HasIndex(log => log.CreatedAtUtc);

        modelBuilder.Entity<EmailLog>()
            .HasIndex(log => new { log.Kind, log.Status });

        modelBuilder.Entity<EmailLog>()
            .HasIndex(log => log.ToAddress);

        modelBuilder.Entity<SavedView>()
            .HasIndex(view => new { view.EmployeeId, view.Surface, view.Name })
            .IsUnique();

        modelBuilder.Entity<SavedView>()
            .HasIndex(view => new { view.EmployeeId, view.Surface });

        modelBuilder.Entity<ConsentTemplate>()
            .HasIndex(template => new { template.ConsentType, template.Version, template.Language })
            .IsUnique();

        modelBuilder.Entity<PatientConsent>()
            .HasOne(consent => consent.Patient)
            .WithMany()
            .HasForeignKey(consent => consent.PatientId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<PatientConsent>()
            .HasIndex(consent => new { consent.PatientId, consent.ConsentType, consent.AcceptedAtUtc });

        modelBuilder.Entity<GdprRequest>()
            .HasIndex(request => new { request.PatientId, request.RequestedAtUtc });

        modelBuilder.Entity<CommunicationTemplate>()
            .HasIndex(template => new
            {
                template.Code,
                template.Channel,
                template.Language,
                template.ScopeType,
                template.ScopeId
            })
            .IsUnique();

        modelBuilder.Entity<CommunicationTemplate>()
            .HasIndex(template => new { template.Channel, template.Code, template.Language });

        modelBuilder.Entity<SmsLog>()
            .HasIndex(log => log.CreatedAtUtc);

        modelBuilder.Entity<SmsLog>()
            .HasIndex(log => log.PersonId);
    }

    private void ConfigureContactRelationships(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ContactPhoneNumber>()
            .HasOne(cpn => cpn.Contact)
            .WithMany(c => c.PhoneNumbers)
            .HasForeignKey(cpn => cpn.ContactId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<ContactEmail>()
            .HasOne(ce => ce.Contact)
            .WithMany(c => c.Emails)
            .HasForeignKey(ce => ce.ContactId)
            .OnDelete(DeleteBehavior.Cascade);

        // Login lookups filter by email; varchar (not longtext) is required
        // for a MySQL index. RFC 3696 caps email addresses at 320 characters.
        modelBuilder.Entity<ContactEmail>()
            .Property(ce => ce.Email)
            .HasMaxLength(320);

        modelBuilder.Entity<ContactEmail>()
            .HasIndex(ce => ce.Email);

        modelBuilder.Entity<ContactToObject>()
            .HasOne(cto => cto.Contact)
            .WithMany(c => c.ContactToObjects)
            .HasForeignKey(cto => cto.ContactId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<ContactToObject>()
            .HasIndex(cto => new { cto.ObjectId, cto.ObjectType, cto.ContactId })
            .IsUnique();
    }

    private void ConfigureAddressRelationships(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Person>()
            .HasOne(p => p.Address)
            .WithOne(a => a.Person)
            .HasForeignKey<Person>(p => p.AddressId);

        modelBuilder.Entity<Hospital>()
            .HasOne(h => h.Address)
            .WithOne(a => a.Hospital)
            .HasForeignKey<Hospital>(h => h.AddressId);
    }

    private void ConfigureTranslationRelationships(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ExaminationType>()
            .HasOne(e => e.NameTranslation)
            .WithMany()
            .HasForeignKey(e => e.NameTranslationId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<EventType>()
            .HasOne(e => e.NameTranslation)
            .WithMany()
            .HasForeignKey(e => e.NameTranslationId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<Drug>()
            .HasOne(d => d.NameTranslation)
            .WithMany()
            .HasForeignKey(d => d.NameTranslationId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<DrugCategory>()
            .HasOne(dc => dc.NameTranslation)
            .WithMany()
            .HasForeignKey(dc => dc.NameTranslationId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<Symptom>()
            .HasOne(s => s.NameTranslation)
            .WithMany()
            .HasForeignKey(s => s.NameTranslationId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<InjuryType>()
            .HasOne(i => i.NameTranslation)
            .WithMany()
            .HasForeignKey(i => i.NameTranslationId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<VaccineType>()
            .HasOne(v => v.NameTranslation)
            .WithMany()
            .HasForeignKey(v => v.NameTranslationId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<Role>()
            .HasOne(r => r.NameTranslation)
            .WithMany()
            .HasForeignKey(r => r.NameTranslationId)
            .OnDelete(DeleteBehavior.SetNull);
    }

    private void ConfigureFormSubmissionRelationships(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<FormSubmission>()
            .HasOne(fs => fs.Patient)
            .WithMany(p => p.FormSubmissions)
            .HasForeignKey(fs => fs.PatientId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<FormSubmission>()
            .HasOne(fs => fs.Event)
            .WithMany(e => e.FormSubmissions)
            .HasForeignKey(fs => fs.EventId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<FormSubmissionMedication>()
            .HasOne(fsm => fsm.FormSubmission)
            .WithOne(fs => fs.Medication)
            .HasForeignKey<FormSubmissionMedication>(fsm => fsm.FormSubmissionId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<FormSubmissionLifestyle>()
            .HasOne(fsl => fsl.FormSubmission)
            .WithOne(fs => fs.Lifestyle)
            .HasForeignKey<FormSubmissionLifestyle>(fsl => fsl.FormSubmissionId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<FormSubmissionReproductiveHealth>()
            .HasOne(fsr => fsr.FormSubmission)
            .WithOne(fs => fs.ReproductiveHealth)
            .HasForeignKey<FormSubmissionReproductiveHealth>(fsr => fsr.FormSubmissionId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<FormSubmissionConsent>()
            .HasOne(fsc => fsc.FormSubmission)
            .WithOne(fs => fs.Consent)
            .HasForeignKey<FormSubmissionConsent>(fsc => fsc.FormSubmissionId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<SicknessHistory>()
            .HasOne(sh => sh.FormSubmission)
            .WithMany(fs => fs.SicknessHistories)
            .HasForeignKey(sh => sh.FormSubmissionId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    private void ConfigurePermissionsRelationships(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Permission>()
            .Property(p => p.Code)
            .HasMaxLength(100)
            .IsRequired();

        modelBuilder.Entity<Permission>()
            .HasIndex(p => p.Code)
            .IsUnique();

        modelBuilder.Entity<Permission>()
            .Property(p => p.Description)
            .HasMaxLength(500);

        modelBuilder.Entity<RolePermission>()
            .HasOne(rp => rp.Role)
            .WithMany()
            .HasForeignKey(rp => rp.RoleId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<RolePermission>()
            .HasOne(rp => rp.Permission)
            .WithMany(p => p.RolePermissions)
            .HasForeignKey(rp => rp.PermissionId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<RolePermission>()
            .Property(rp => rp.Effect)
            .HasMaxLength(10)
            .IsRequired();

        modelBuilder.Entity<RolePermission>()
            .HasIndex(rp => new { rp.RoleId, rp.PermissionId })
            .IsUnique();

        modelBuilder.Entity<EmployeePermission>()
            .HasOne(ep => ep.User)
            .WithMany()
            .HasForeignKey(ep => ep.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<EmployeePermission>()
            .HasOne(ep => ep.Permission)
            .WithMany(p => p.EmployeePermissions)
            .HasForeignKey(ep => ep.PermissionId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<EmployeePermission>()
            .Property(ep => ep.Effect)
            .HasMaxLength(10)
            .IsRequired();

        modelBuilder.Entity<EmployeePermission>()
            .Property(ep => ep.ScopeType)
            .HasMaxLength(50);

        modelBuilder.Entity<EmployeePermission>()
            .HasIndex(ep => new { ep.UserId, ep.PermissionId, ep.ScopeType, ep.ScopeId })
            .IsUnique();
    }
}

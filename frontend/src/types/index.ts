export interface Doctor {
  id: number;
  firstName: string;
  lastName: string;
  email: string;
  specialization: string;
  licenseNumber: string;
  isActive: boolean;
  createdAt: string;
  lastLoginAt?: string;
}

export interface Employee {
  id: number;
  firstName: string;
  lastName: string;
  email: string;
  countryCode?: string;
  countryScopeId?: number;
  titleBefore?: string;
  titleAfter?: string;
  uid: string;
  active: boolean;
  lastLoginAt?: string;
  fullName: string;
  passwordExpiration?: string;
  roles?: string[];
  defaultPath?: string | null;
}

export interface EmployeeListItem {
  employeeId: number;
  createdByEmployeeId?: number;
  personId: number;
  firstName: string;
  lastName: string;
  email: string;
  phoneNumber: string;
  uid: string;
  gender: string;
  titleBefore?: string;
  titleAfter?: string;
  active: boolean;
  lastLoginAt?: string;
  passwordExpiration: string;
  roles: string[];
  fullName: string;
  countryCode: string;
  hospitalIds: number[];
}

export interface UpdateEmployeeRequest {
  firstName: string;
  lastName: string;
  email: string;
  phoneNumber: string;
  uid: string;
  gender: string;
  titleBefore?: string;
  titleAfter?: string;
  active: boolean;
  roleIds: number[];
  countryCode?: string;
  hospitalIds?: number[];
}

export interface UpdateEmployeeResponse {
  success: boolean;
  message: string;
  employee?: EmployeeListItem;
}

export interface Role {
  id: number;
  name: string;
  defaultPath?: string | null;
}

export interface CreateRoleRequest {
  name: string;
  defaultPath?: string | null;
}

export interface Permission {
  id: number;
  code: string;
  description?: string | null;
}

export interface EmployeePermission {
  id: number;
  userId: number;
  permissionId: number;
  effect: string;
  scopeType?: string | null;
  scopeId?: number | null;
}

export interface RolePermissionAssignment {
  permissionId: number;
  code: string;
  effect: string;
}

export interface CreateEmployeeRequest {
  firstName: string;
  lastName: string;
  email: string;
  phoneNumber: string;
  uid: string;
  gender: string;
  password: string;
  titleBefore?: string;
  titleAfter?: string;
  active: boolean;
  roleIds?: number[];
  countryCode?: string;
  hospitalIds?: number[];
}

export interface CreateEmployeeResponse {
  employeeId: number;
  personId: number;
  email: string;
  fullName: string;
  uid: string;
  active: boolean;
}

export interface LoginRequest {
  email: string;
  password: string;
}

export interface ChangePasswordRequest {
  currentPassword: string;
  newPassword: string;
  confirmPassword: string;
}

export interface LoginResponse {
  token: string;
  refreshToken?: string;
  refreshTokenExpiresAt?: string;
  email: string;
  fullName: string;
  passwordExpiration?: string;
  requiresPasswordChange: boolean;
}

export interface DashboardStats {
  totalEmployees: number;
  lastLogin?: string;
  systemStatus: string;
}

export interface Patient {
  id: number;
  personId: number;
  firstName: string;
  lastName: string;
  birthDate: string;
  phoneNumber?: string;
  email?: string;
  insuranceNumber: number;
  gender: string;
  createdAt: string;
  uid: string;
  titleBefore?: string;
  titleAfter?: string;
  alive: boolean;
  fullName: string;
  photoUrl?: string;
  isDeleted?: boolean;
  homeHospitalId?: number | null;
  homeHospitalName?: string | null;
  createdByEmployeeId?: number | null;
  canDelete?: boolean;
}

export interface PatientSearchResponse {
  patients: Patient[];
  totalCount: number;
  hasMore: boolean;
}

export interface UpdatePatientRequest {
  firstName: string;
  lastName: string;
  birthDate: string;
  phoneNumber?: string;
  email?: string;
  insuranceNumber: number;
  gender: string;
  uid: string;
  titleBefore?: string;
  titleAfter?: string;
  alive: boolean;
  comment?: string;
}

export interface PatientQuickPreview {
  hasCovidVaccination: boolean;
  hasFluVaccination: boolean;
  hasDiabetes: boolean;
  hasHypertension: boolean;
  hasHeartDisease: boolean;
  hasAllergies: boolean;
  recentEventsCount: number;
  upcomingAppointmentsCount: number;
  lastVisit?: string;
  lastVisitType?: string;
}

export interface QuickPreviewSettings {
  showCovidVaccination: boolean;
  showFluVaccination: boolean;
  showDiabetes: boolean;
  showHypertension: boolean;
  showHeartDisease: boolean;
  showAllergies: boolean;
  showRecentEvents: boolean;
  showUpcomingAppointments: boolean;
  showLastVisit: boolean;
}

export interface SicknessHistory {
  id: number;
  sicknessName: string;
  hadSickness?: boolean;
  sicknessWhen?: string;
  vaccinated?: boolean;
  vaccinationWhen?: string;
  notes?: string;
}

export interface FormSubmissionMedication {
  id: number;
  medBloodPressure: boolean;
  medHeart: boolean;
  medCholesterol: boolean;
  medBloodThinners: boolean;
  medDiabetes: boolean;
  medThyroid: boolean;
  medNerves: boolean;
  medPsych: boolean;
  medDigestion: boolean;
  medPain: boolean;
  medDehydration: boolean;
  medBreathing: boolean;
  medAntibiotics: boolean;
  medSupplements: boolean;
  medAllergies: boolean;
}

export interface FormSubmissionLifestyle {
  id: number;
  poorSleep: boolean;
  digestiveIssues: boolean;
  physicalStress: boolean;
  mentalStress: boolean;
  smoking: boolean;
  fatigue: boolean;
  lastMealHours?: number;
  vaccinesAfter2023: boolean;
  additionalHealthInfo?: string;
}

export interface FormSubmissionReproductiveHealth {
  id: number;
  lastMenstruationDate?: string;
  menstruationCycleDays?: number;
  yearsSinceLastMenstruation?: number;
  gaveBirth: boolean;
  birthCount?: number;
  birthWhen?: string;
  breastfed: boolean;
  breastfeedingMonths?: number;
  breastfeedingInflammation: boolean;
  endedWithInflammation: boolean;
  contraception: boolean;
  contraceptionDuration?: string;
  estrogen: boolean;
  estrogenType?: string;
  interruption: boolean;
  interruptionCount?: number;
  miscarriage: boolean;
  miscarriageCount?: number;
  breastInjury: boolean;
  mammogram: boolean;
  mammogramCount?: number;
  breastBiopsy: boolean;
  breastImplants: boolean;
  breastSurgery: boolean;
  breastSurgeryType?: string;
  familyTumors: boolean;
  familyTumorType?: string;
}

export interface FormSubmissionConsent {
  id: number;
  confirmAccuracy: boolean;
  termsAccepted: boolean;
  signaturePlace?: string;
  signatureDate?: string;
  signatureVector?: string;
}

export interface FormSubmission {
  id: number;
  patientId: number;
  eventId: number;
  submittedAtUtc: string;
  medication?: FormSubmissionMedication;
  lifestyle?: FormSubmissionLifestyle;
  reproductiveHealth?: FormSubmissionReproductiveHealth;
  consent?: FormSubmissionConsent;
  sicknessHistories: SicknessHistory[];
}

export interface PatientDetail {
  id: number;
  personId: number;
  firstName: string;
  lastName: string;
  birthDate: string;
  phoneNumber?: string;
  email?: string;
  insuranceNumber: number;
  gender: string;
  createdAt: string;
  uid: string;
  titleBefore?: string;
  titleAfter?: string;
  alive: boolean;
  fullName: string;
  age: number;
  comment?: string;
  photoUrl?: string;
  quickPreview: PatientQuickPreview;
  quickPreviewSettings: QuickPreviewSettings;
  formSubmission?: FormSubmission;
  events: PatientEvent[];
  appointments: PatientAppointment[];
  documents: PatientDocument[];
}

/** Master-data values proposed by a public intake submission. */
export interface MasterDataChanges {
  firstName?: string | null;
  lastName?: string | null;
  dateOfBirth?: string | null;
  gender?: string | null;
  insuranceNumber?: number | null;
  email?: string | null;
  phoneNumber?: string | null;
  address?: string | null;
  postalCode?: string | null;
}

export interface IntakeChangeRequest {
  id: number;
  patientId: number;
  intakeEventId?: number | null;
  status: 'Pending' | 'Approved' | 'Rejected';
  summary?: string | null;
  changes: MasterDataChanges;
  createdAtUtc: string;
  reviewedAtUtc?: string | null;
  reviewedByEmployeeId?: number | null;
}

export interface PatientMergePreview {
  sourcePatientId: number;
  targetPatientId: number;
  sourceName: string;
  targetName: string;
  sourceUid: string;
  targetUid: string;
  events: number;
  visits: number;
  documents: number;
  formSubmissions: number;
  consents: number;
  evaluationCases: number;
  intakeChanges: number;
  gdprRequests: number;
  reservationSlots: number;
  reservations: number;
  appointments: number;
  emailLogs: number;
  smsLogs: number;
  intakeLinks: number;
}

export interface PatientMergeResult {
  sourcePatientId: number;
  targetPatientId: number;
  targetName: string;
  targetUid: string;
  movedEvents: number;
  movedVisits: number;
  movedDocuments: number;
  movedFormSubmissions: number;
  movedConsents: number;
  movedEvaluationCases: number;
  movedIntakeChanges: number;
  movedPersonReferences: number;
}

export interface ExaminationDocument {
  id: number;
  fileName: string;
  uploadedAt: string;
  fileSize: number;
}

export interface ExaminationListItem {
  id: number;
  eventId: number;
  happenedAt: string;
  happenedTo?: string;
  examinationTypeId: number;
  examinationTypeName: string;
  patientId: number;
  personId: number;
  patientFirstName: string;
  patientLastName: string;
  patientCountryCode: string;
  examinationCountryCode: string;
  hospitalId?: number;
  hospitalName?: string;
  hospitalCountryScopeId?: number;
  documentCount: number;
  documents: ExaminationDocument[];
}

export interface ExaminationSearchResponse {
  totalCount: number;
  page: number;
  limit: number;
  items: ExaminationListItem[];
}

export interface ExaminationWithDocuments {
  id: number;
  name: string;
  documents: ExaminationDocument[];
}

export interface PatientEvent {
  id: number;
  eventTypeName: string;
  happenedAt: string;
  happenedTo?: string;
  comment?: string;
  drugUses: string[];
  examinations: ExaminationWithDocuments[];
  symptoms: string[];
  injuries: string[];
  vaccines: string[];
  hasPregnancy: boolean;
}

export interface PatientAppointment {
  id: number;
  startTime: string;
  endTime: string;
  doctorName: string;
  equipmentName?: string;
  hospitalName: string;
}

export interface PatientDocument {
  id: number;
  fileName: string;
  uploadedAt: string;
  fileSize: number;
}

export interface EventType {
  id: number;
  name: string;
}

export interface Drug {
  id: number;
  name: string;
}

export interface DrugCategory {
  id: number;
  name: string;
}

export interface ExaminationType {
  id: number;
  name: string;
}

export interface Symptom {
  id: number;
  name: string;
}

export interface InjuryType {
  id: number;
  name: string;
}

export interface VaccineType {
  id: number;
  name: string;
}

export interface EventOptions {
  eventTypes: EventType[];
  drugs: Drug[];
  drugCategories: DrugCategory[];
  examinationTypes: ExaminationType[];
  symptoms: Symptom[];
  injuryTypes: InjuryType[];
  vaccineTypes: VaccineType[];
}

export interface DrugUseRequest {
  drugId: number;
  categoryIds: number[];
}

export interface CreateEventRequest {
  patientId: number;
  eventTypeId: number;
  happenedAt: string;
  happenedTo?: string;
  comment?: string;
  eventGroupId?: string;
  drugUses: DrugUseRequest[];
  examinationTypeIds: number[];
  symptomIds: number[];
  injuryTypeIds: number[];
  vaccineTypeIds: number[];
  isPregnant?: boolean;
  pregnancyResult?: boolean;
}

export interface CreateEventGroupRequest {
  patientId: number;
  events: CreateEventRequest[];
}

export interface CreateEventGroupResponse {
  eventGroupId: string;
  eventIds: number[];
}

export interface ExaminationRoom {
  id: number;
  name: string;
  description?: string;
  hospitalId: number;
  isActive: boolean;
  createdAt: string;
  updatedAt: string;
}

export interface Hospital {
  id: number;
  name?: string;
  countryScopeId?: number;
  address?: {
    street?: string;
    city?: string;
    postalCode?: string;
    country?: string;
  };
  active?: boolean;
  companyIco?: string;
  companyName?: string;
  parentHospitalId?: number;
}

export interface DoctorExaminationRoom {
  id: number;
  doctorId: number;
  examinationRoomId: number;
  roomName: string;
  hospitalId: number;
  assignedAt: string;
}

export interface DoctorHospital {
  id: number;
  name: string;
  address?: string;
}

export interface DoctorRoom {
  id: number;
  name: string;
  description?: string;
  hospitalId: number;
}

export interface RoomDoctor {
  id: number;
  fullName: string;
}

export interface Reservation {
  id: number;
  doctorId: number;
  doctorName?: string;
  personId: number;
  personName?: string;
  examinationRoomId: number;
  roomName?: string;
  examinationTypeId: number;
  examinationTypeName?: string;
  startDateTime: string;
  endDateTime: string;
  notes?: string;
  status: string;
  createdAt: string;
  updatedAt: string;
}

export type ReservationSlotStatus = 'UNAVAILABLE' | 'AVAILABLE' | 'BLOCKED' | 'RESERVED';

export interface ReservationSlot {
  id: number;
  hospitalId: number;
  hospitalName?: string;
  doctorId?: number;
  doctorName?: string;
  personId?: number;
  personName?: string;
  pendingPersonName?: string;
  pendingPersonEmail?: string;
  pendingPersonPhoneNumber?: string;
  hasPendingPerson?: boolean;
  examinationTypeId?: number;
  examinationTypeName?: string;
  /** Types that may be booked into this slot; empty means any type. */
  allowedExaminationTypes?: ExaminationType[];
  allowsAnyExaminationType?: boolean;
  startDateTime: string;
  endDateTime: string;
  publicNote?: string;
  internalNote?: string;
  status: ReservationSlotStatus;
  createdAt: string;
  updatedAt: string;
}

export interface CreateReservationSlotItemRequest {
  startDateTime: string;
  endDateTime: string;
  publicNote?: string;
  internalNote?: string;
  status?: ReservationSlotStatus;
  allowedExaminationTypeIds?: number[];
}

export interface CreateReservationSlotsRequest {
  hospitalId: number;
  slots: CreateReservationSlotItemRequest[];
  allowedExaminationTypeIds?: number[];
  language?: string;
}

export interface UpdateReservationSlotRequest {
  startDateTime?: string;
  endDateTime?: string;
  publicNote?: string;
  internalNote?: string;
  status?: ReservationSlotStatus;
  /** Undefined keeps the current set; [] clears it to "any type". */
  allowedExaminationTypeIds?: number[];
  language?: string;
}

export interface BlockReservationSlotPersonRequest {
  firstName: string;
  lastName: string;
  phoneNumber?: string;
  email?: string;
}

export interface BlockReservationSlotRequest {
  personId?: number;
  newPerson?: BlockReservationSlotPersonRequest;
  examinationTypeId: number;
}

export interface ConfirmReservationSlotRequest {
  doctorId: number;
}

export interface CopyReservationSlotsDayRequest {
  sourceDate: string;
  targetDate: string;
  preserveStatus?: boolean;
}

export interface CreateReservationPersonRequest {
  firstName: string;
  lastName: string;
  phoneNumber?: string;
  email?: string;
}

export interface CreateReservationRequest {
  doctorId: number;
  personId?: number;
  newPerson?: CreateReservationPersonRequest;
  examinationRoomId: number;
  examinationTypeId: number;
  startDateTime: string;
  endDateTime: string;
  notes?: string;
}

export interface UpdateReservationRequest {
  startDateTime?: string;
  endDateTime?: string;
  notes?: string;
  status?: string;
}

export interface CreateIntakeFormLinkRequest {
  personId: number;
  reservationId?: number;
  expiresInHours?: number;
}

export interface IntakeFormLinkResponse {
  linkId: number;
  token: string;
  intakePath: string;
  expiresAtUtc: string;
  personId: number;
  personName: string;
  reservationId?: number;
}

/** Values returned by the backend to prefill the public intake form. */
export interface IntakeFormPrefill {
  firstName?: string | null;
  lastName?: string | null;
  dateOfBirth?: string | null;
  gender?: string | null;
  insuranceNumber?: number | null;
  email?: string | null;
  phoneNumber?: string | null;
  address?: string | null;
  postalCode?: string | null;
  weight?: number | null;
  height?: number | null;

  medBloodPressure?: boolean | null;
  medHeart?: boolean | null;
  medCholesterol?: boolean | null;
  medBloodThinners?: boolean | null;
  medDiabetes?: boolean | null;
  medThyroid?: boolean | null;
  medNerves?: boolean | null;
  medPsych?: boolean | null;
  medDigestion?: boolean | null;
  medPain?: boolean | null;
  medDehydration?: boolean | null;
  medBreathing?: boolean | null;
  medAntibiotics?: boolean | null;
  medSupplements?: boolean | null;
  medAllergies?: boolean | null;

  poorSleep?: boolean | null;
  digestiveIssues?: boolean | null;
  physicalStress?: boolean | null;
  mentalStress?: boolean | null;
  smoking?: boolean | null;
  fatigue?: boolean | null;
  lastMealHours?: string | null;

  hadCovid?: boolean | null;
  covidWhen?: string | null;
  covidVaccine?: boolean | null;
  vaccinesAfter2023?: boolean | null;

  lastMenstruationDate?: string | null;
  menstruationCycleDays?: number | null;
  yearsSinceLastMenstruation?: number | null;
  gaveBirth?: boolean | null;
  birthCount?: number | null;
  birthWhen?: string | null;
  breastfed?: boolean | null;
  breastfeedingMonths?: number | null;
  breastfeedingInflammation?: boolean | null;
  endedWithInflammation?: boolean | null;
  contraception?: boolean | null;
  contraceptionDuration?: string | null;
  estrogen?: boolean | null;
  estrogenType?: string | null;
  interruption?: boolean | null;
  interruptionCount?: number | null;
  miscarriage?: boolean | null;
  miscarriageCount?: number | null;
  breastInjury?: boolean | null;
  mammogram?: boolean | null;
  mammogramCount?: number | null;
  breastBiopsy?: boolean | null;
  breastImplants?: boolean | null;
  breastSurgery?: boolean | null;
  breastSurgeryType?: string | null;
  familyTumors?: boolean | null;
  familyTumorType?: string | null;

  additionalHealthInfo?: string | null;
}

export interface IntakeFormLinkInfo {
  personId: number;
  firstName: string;
  lastName: string;
  reservationId?: number;
  reservationSlotId?: number;
  visitId?: number;
  expiresAtUtc: string;
  /** cs / nl / en derived from the reservation country. */
  language: string;
  /** Whether an active GDPR template exists for the form language. */
  gdprAvailable: boolean;
  /** Version of the active GDPR template for the form language. */
  gdprVersion?: string | null;
  visitStartUtc?: string | null;
  canEdit: boolean;
  alreadySubmitted: boolean;
  prefill: IntakeFormPrefill;
}

/** Active SysAdmin "preview as employee" session (UI-side bookkeeping). */
export interface ImpersonationState {
  employeeId: number;
  fullName: string;
  adminName: string;
}

/** Response of POST /api/admin/employees/{id}/impersonate. */
export interface ImpersonationResponse {
  token: string;
  employeeId: number;
  fullName: string;
  email: string;
  roles: string[];
  impersonatorName: string;
}

export interface AuthContextType {
  user: Employee | null;
  token: string | null;
  login: (email: string, password: string) => Promise<{ success: boolean; error?: string }>;
  /** Clear the session; notifyServer=false is used for 401-driven cleanup. */
  logout: (notifyServer?: boolean) => void;
  changePassword: (
    currentPassword: string,
    newPassword: string,
    confirmPassword: string
  ) => Promise<{ success: boolean; error?: string }>;
  createEmployee: (employeeData: CreateEmployeeRequest) => Promise<CreateEmployeeResponse | null>;
  /** Current preview session, or null when signed in normally. */
  impersonation: ImpersonationState | null;
  /** Switch to the target employee's view (SysAdmin only; enforced server-side). */
  startImpersonation: (employeeId: number) => Promise<{ success: boolean; error?: string }>;
  /** Return to the administrator's own session. */
  stopImpersonation: () => Promise<void>;
  isAuthenticated: boolean;
  loading: boolean;
  requiresPasswordChange: boolean;
}

/** Resolved administrative scope of the signed-in employee (gateway /api/admin/employees/scope). */
export interface AdminScope {
  employeeId: number | null;
  roles: string[];
  hasFullAccess: boolean;
  isCountryAdmin: boolean;
  isCenterAdmin: boolean;
  hospitalIds: number[];
  administeredCountryScopeIds: number[];
  assignableRoleNames: string[];
}

/** One measured slice of a MEIK .tdb measurement (Vyhodnocování). */
export interface TdbSlice {
  index: number;
  depthMm: number;
  width: number;
  height: number;
  min: number;
  max: number;
  mean: number;
  /** Base64 of width*height little-endian float32 samples. */
  values: string;
  histogram: {
    counts: number[];
    edges: number[];
  };
}

/** Anonymised TDB measurement attached to an evaluation case. */
export interface TdbMeasurement {
  width: number;
  height: number;
  windowLow: number;
  windowHigh: number;
  /** Shared X-axis range of the slice histograms (MEIK panel extremes). */
  histogramLow: number;
  histogramHigh: number;
  noiseLevel: number;
  slices: TdbSlice[];
}

/** One doctor's independent evaluation of a measurement. */
export interface EvaluationReview {
  id: number;
  doctorName?: string | null;
  annotationsJson?: string | null;
  recommendation?: string | null;
  outcome?: string | null;
  evaluatedAtUtc: string;
}

/** A Vyhodnocování case (one measured .tdb). */
export interface EvaluationCase {
  id: number;
  patientId: number | null;
  patientName?: string | null;
  title: string;
  imageKey: string;
  annotationsJson?: string | null;
  recommendation?: string | null;
  outcome?: string | null;
  side?: string | null;
  posture?: string | null;
  conditions?: string | null;
  tdb?: TdbMeasurement | null;
  evaluatedAtUtc?: string | null;
  isEvaluated: boolean;
  /** Closed from the measurements overview instead of two doctor reviews. */
  isManuallyEvaluated?: boolean;
  reviewCount: number;
  maxReviews: number;
  reviews?: EvaluationReview[] | null;
}

/** Evaluated measurement stored in a visit (interactive report). */
export interface VisitEvaluationSummary {
  caseId: number;
  title: string;
  side?: string | null;
  posture?: string | null;
  reviewCount: number;
  lastEvaluatedAtUtc?: string | null;
  isManuallyEvaluated?: boolean;
}

/** Visit ("návštěva") of a patient. */
export interface VisitListItem {
  id: number;
  visitDate: string;
  note?: string | null;
  documentCount: number;
  hasIntakeForm: boolean;
  sourceEventId?: number | null;
}

export interface VisitDocumentItem {
  documentId: number;
  fileName: string;
  originalFileName: string;
  uploadedAt: string;
  fileSize: number;
  /** MEIK .tdb measurement: rendered in-app, never opened as PDF. */
  isTdb: boolean;
}

/** One .tdb file in the measurements overview. */
export interface MeasurementDocument {
  documentId: number;
  originalFileName: string;
  uploadedAt: string;
  fileSize: number;
  evaluationCaseId?: number | null;
}

/** One visit row in the measurements overview. */
export interface MeasurementVisit {
  visitId: number;
  patientId: number;
  patientName: string;
  patientUid: string;
  visitDate: string;
  status: 'evaluated' | 'partial' | 'pending';
  evaluationCaseCount: number;
  evaluatedCaseCount: number;
  isManuallyEvaluated: boolean;
  lastEvaluatedAtUtc?: string | null;
  documents: MeasurementDocument[];
}

export interface MeasurementListResponse {
  total: number;
  items: MeasurementVisit[];
}

export interface VisitDetail {
  id: number;
  patientId: number;
  visitDate: string;
  note?: string | null;
  sourceEventId?: number | null;
  documents: VisitDocumentItem[];
  evaluations: VisitEvaluationSummary[];
  intakeForm?: string | null;
}

/** Result of the paper intake-form digitisation (AI service). */
/** One detected field box on a rendered intake-form page (normalized 0–1). */
export interface IntakeDigitisationRegion {
  field: string;
  page: number;
  x: number;
  y: number;
  width: number;
  height: number;
  /** Raw OCR text read from the box. */
  text: string;
  confidence: number | null;
  /** Accepted/parsed value, or "marked"/"empty" for checkbox cells. */
  value: string | number | boolean | null;
  warning: boolean;
}

/** Rendered page image returned for the side-by-side detection preview. */
export interface IntakeDigitisationPreviewPage {
  page: number;
  width: number;
  height: number;
  /** Base64 JPEG (no data: prefix). */
  image: string;
}

export interface IntakeDigitisationResult {
  isIntakeForm: boolean;
  confidence: number;
  language: string;
  fields: Record<string, string | number | boolean | null>;
  warnings: string[];
  text?: string;
  pageCount?: number;
  pageTexts?: string[];
  previewPages?: IntakeDigitisationPreviewPage[];
  regions?: IntakeDigitisationRegion[];
}

// The API's JSON contract (src/MedicalCenter.Api, /openapi/v1.json). Enums travel as names; dates as ISO strings:
// `yyyy-MM-dd` for clinic-local dates, ISO 8601 with an offset for instants (ADR-0007).

export type Role = 'Patient' | 'Doctor' | 'Administrator';

export type AppointmentStatus = 'PendingEligibility' | 'Confirmed' | 'Cancelled' | 'Completed' | 'Rejected' | 'Expired';

export type Shift = 'Morning' | 'Afternoon';

export type DayOfWeek = 'Sunday' | 'Monday' | 'Tuesday' | 'Wednesday' | 'Thursday' | 'Friday' | 'Saturday';

export interface LoginResponse {
  accessToken: string;
  tokenType: string;
  expiresAtUtc: string;
}

export interface Me {
  userId: string | null;
  role: Role | null;
  locationId: string | null;
  doctorId: string | null;
  patientId: string | null;
}

export interface ClinicLocation {
  id: string;
  code: string;
  name: string;
  address: string;
  timeZone: string;
}

export interface Specialty {
  id: string;
  name: string;
}

export interface Page<T> {
  items: T[];
  page: number;
  pageSize: number;
  hasMore: boolean;
}

export interface AvailableSlot {
  slotId: string;
  locationId: string;
  locationName: string;
  timeZone: string;
  doctorId: string;
  doctorName: string;
  specialtyId: string;
  specialtyName: string;
  startsAtUtc: string;
  localStart: string;
  localEnd: string;
}

export interface Appointment {
  id: string;
  status: AppointmentStatus;
  slotId: string;
  locationId: string;
  locationName: string;
  timeZone: string;
  doctorId: string;
  doctorName: string;
  specialtyName: string;
  patientId: string;
  patientName: string;
  startsAtUtc: string;
  localStart: string;
  localEnd: string;
  holdExpiresAtUtc: string | null;
  cancelledBy: 'Patient' | 'Clinic' | null;
  statusReason: string | null;
}

export interface Doctor {
  id: string;
  locationId: string;
  firstName: string;
  lastName: string;
  specialtyId: string;
  shift: Shift;
  workingDays: DayOfWeek[];
  coversSundayEmergencies: boolean;
  isActive: boolean;
}

export interface DoctorInput {
  firstName: string;
  lastName: string;
  specialtyId: string;
  shift: Shift;
  workingDays: DayOfWeek[];
  coversSundayEmergencies: boolean;
}

export interface Slot {
  id: string;
  startsAtUtc: string;
  localStart: string;
  localEnd: string;
  isBookable: boolean;
}

export interface ScheduleDay {
  date: string;
  dayOfWeek: DayOfWeek;
  isDayOff: boolean;
  slots: Slot[];
}

export interface WeekSchedule {
  doctorId: string;
  timeZone: string;
  weekStart: string;
  weekEnd: string;
  days: ScheduleDay[];
}

export interface DoctorSlot {
  slot: Slot;
  appointment: { id: string; status: AppointmentStatus; patientName: string } | null;
}

export interface DoctorWeek {
  doctorId: string;
  timeZone: string;
  weekStart: string;
  weekEnd: string;
  days: (Omit<ScheduleDay, 'slots'> & { slots: DoctorSlot[] })[];
}

export interface DayOff {
  id: string;
  doctorId: string;
  date: string;
  reason: string | null;
  createdAtUtc: string;
}

export interface DayOffResult {
  dayOff: DayOff;
  slotsBlocked: number;
  cancelledAppointmentIds: string[];
}

export interface GenerateWeekResult {
  locationId: string;
  timeZone: string;
  weekStart: string;
  weekEnd: string;
  doctors: number;
  slotsPlanned: number;
  slotsCreated: number;
}

/** RFC 9457 ProblemDetails with the API's `code` extension. */
export interface Problem {
  title?: string;
  status?: number;
  detail?: string;
  code?: string;
  appointmentId?: string;
  errors?: Record<string, string[]>;
}

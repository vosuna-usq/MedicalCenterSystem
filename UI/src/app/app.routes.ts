import { Routes } from '@angular/router';

import { homeRedirectGuard, roleGuard, signedOutGuard } from './core/guards';

export const routes: Routes = [
  { path: '', pathMatch: 'full', canActivate: [homeRedirectGuard], children: [] },
  {
    path: 'login',
    title: 'Sign in · Medical Center',
    canActivate: [signedOutGuard],
    loadComponent: () => import('./features/login/login').then((m) => m.LoginPage),
  },
  {
    path: 'patient',
    canActivate: [roleGuard('Patient')],
    children: [
      {
        path: 'search',
        title: 'Book an appointment · Medical Center',
        loadComponent: () => import('./features/patient/search').then((m) => m.SearchPage),
      },
      {
        path: 'appointments',
        title: 'My appointments · Medical Center',
        loadComponent: () => import('./features/patient/my-appointments').then((m) => m.MyAppointmentsPage),
      },
      {
        path: 'appointments/:id',
        title: 'Appointment · Medical Center',
        loadComponent: () => import('./features/patient/appointment-detail').then((m) => m.AppointmentDetailPage),
      },
    ],
  },
  {
    path: 'doctor',
    canActivate: [roleGuard('Doctor')],
    children: [
      {
        path: 'schedule',
        title: 'My week · Medical Center',
        loadComponent: () => import('./features/doctor/doctor-week').then((m) => m.DoctorWeekPage),
      },
    ],
  },
  {
    path: 'admin',
    canActivate: [roleGuard('Administrator')],
    children: [
      {
        path: 'doctors',
        title: 'Doctors · Medical Center',
        loadComponent: () => import('./features/admin/doctors').then((m) => m.DoctorsPage),
      },
      {
        path: 'doctors/:id',
        title: 'Doctor schedule · Medical Center',
        loadComponent: () => import('./features/admin/doctor-detail').then((m) => m.DoctorDetailPage),
      },
      {
        path: 'appointments',
        title: 'Appointments · Medical Center',
        loadComponent: () => import('./features/admin/appointments').then((m) => m.AdminAppointmentsPage),
      },
    ],
  },
  { path: '**', redirectTo: '' },
];

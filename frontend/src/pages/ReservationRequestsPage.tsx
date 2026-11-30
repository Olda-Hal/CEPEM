import React, { useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useAuth } from '../contexts/AuthContext';
import { useToast } from '../contexts/ToastContext';
import { apiClient, ApiError } from '../utils/api';
import { ReservationPageHeader } from '../components/reservations/ReservationPageHeader';
import {
  addDaysToDateKey,
  useReservationContext
} from '../hooks/useReservationContext';
import { ReservationSlot } from '../types';
import './ReservationSlotsPage.css';
import './ReservationsShared.css';

const createLocalDateTime = (dateValue: string, timeValue: string) =>
  new Date(`${dateValue}T${timeValue}:00`);

const formatDate = (value: string) =>
  new Intl.DateTimeFormat('cs-CZ', { dateStyle: 'medium' }).format(new Date(value));

const formatTime = (value: string) =>
  new Intl.DateTimeFormat('cs-CZ', { hour: '2-digit', minute: '2-digit' }).format(new Date(value));

/** Inbox of unconfirmed reservations requested from the public website. */
export const ReservationRequestsPage: React.FC = () => {
  const { t, i18n } = useTranslation();
  const { user } = useAuth();
  const toast = useToast();
  const queryClient = useQueryClient();
  const { hospitalId, setHospitalId, date, hospitals, hospitalsLoading } = useReservationContext();

  const [fromDate, setFromDate] = useState(date);
  const [toDate, setToDate] = useState(addDaysToDateKey(date, 14));

  const requestsQuery = useQuery({
    queryKey: ['reservation-requests', hospitalId, fromDate, toDate, i18n.language],
    queryFn: async () => {
      const from = createLocalDateTime(fromDate, '00:00');
      const to = new Date(createLocalDateTime(toDate, '00:00'));
      to.setDate(to.getDate() + 1);

      return apiClient.get<ReservationSlot[]>(
        `/api/reservations/slots/hospital/${hospitalId}?from=${encodeURIComponent(from.toISOString())}&to=${encodeURIComponent(to.toISOString())}&status=BLOCKED&language=${encodeURIComponent(i18n.language)}`
      );
    },
    enabled: !!hospitalId
  });

  const requests = requestsQuery.data ?? [];
  const loading = requestsQuery.isLoading || requestsQuery.isFetching;

  const refresh = async () => {
    await queryClient.invalidateQueries({
      queryKey: ['reservation-requests', hospitalId]
    });
  };

  const handleConfirm = async (slot: ReservationSlot) => {
    if (!user?.id) {
      toast.error(t('errors.userNotFound'));
      return;
    }

    try {
      await apiClient.post(`/api/reservations/slots/${slot.id}/confirm`, {
        doctorId: user.id
      });
      await refresh();
      toast.success(t('reservationSlots.messages.confirmedSuccess'));
    } catch (error) {
      const errorMessage =
        error instanceof ApiError ? error.message : t('reservationSlots.errors.confirmFailed');
      toast.error(errorMessage);
      console.error(t('reservationSlots.errors.confirmFailed'), error);
    }
  };

  const handleReject = async (slot: ReservationSlot) => {
    if (!window.confirm(t('reservationSlots.requests.confirmReject'))) {
      return;
    }

    try {
      await apiClient.post(`/api/reservations/slots/${slot.id}/reject`);
      await refresh();
      toast.success(t('reservationSlots.messages.rejectedSuccess'));
    } catch (error) {
      const errorMessage =
        error instanceof ApiError ? error.message : t('reservationSlots.errors.rejectFailed');
      toast.error(errorMessage);
      console.error(t('reservationSlots.errors.rejectFailed'), error);
    }
  };

  const contactOf = (slot: ReservationSlot) =>
    [slot.pendingPersonEmail, slot.pendingPersonPhoneNumber]
      .filter((value): value is string => Boolean(value && value.trim()))
      .join(' · ') || '-';

  return (
    <div className="reservation-slots-page">
      <ReservationPageHeader
        title={t('reservationSlots.pageTitles.requests')}
        description={t('reservationSlots.pageDescriptions.requests')}
      />

      <main className="reservation-slots-layout">
        <section className="panel reservation-toolbar">
          <label>
            <span>{t('reservationSlots.hospital')}</span>
            <select
              value={hospitalId}
              onChange={(event) => setHospitalId(event.target.value)}
              disabled={hospitalsLoading}
            >
              <option value="">{t('reservationSlots.selectHospital')}</option>
              {hospitals.map((hospital) => (
                <option key={hospital.id} value={hospital.id}>
                  {hospital.name || t('reservationSlots.fallbackHospital', { id: hospital.id })}
                </option>
              ))}
            </select>
          </label>
          <label>
            <span>{t('reservationSlots.requests.from')}</span>
            <input
              type="date"
              value={fromDate}
              onChange={(event) => setFromDate(event.target.value)}
            />
          </label>
          <label>
            <span>{t('reservationSlots.requests.to')}</span>
            <input
              type="date"
              value={toDate}
              onChange={(event) => setToDate(event.target.value)}
            />
          </label>
        </section>

        <section className="panel table-panel">
          <div className="panel-header">
            <h3>{t('reservationSlots.requests.overview')}</h3>
            <p>
              {loading
                ? t('reservationSlots.overview.loading')
                : t('reservationSlots.requests.loaded', { count: requests.length })}
            </p>
          </div>

          <div className="slots-table-wrapper">
            <table className="slots-table reservation-requests-table">
              <thead>
                <tr>
                  <th>{t('reservationSlots.table.time')}</th>
                  <th>{t('reservationSlots.table.patient')}</th>
                  <th>{t('reservationSlots.requests.contact')}</th>
                  <th>{t('reservationSlots.table.examination')}</th>
                  <th>{t('reservationSlots.table.publicNote')}</th>
                  <th>{t('reservationSlots.table.actions')}</th>
                </tr>
              </thead>
              <tbody>
                {loading && requests.length === 0 ? (
                  <tr>
                    <td colSpan={6} className="empty-row">
                      {t('common.loading')}
                    </td>
                  </tr>
                ) : requests.length === 0 ? (
                  <tr>
                    <td colSpan={6} className="empty-row">
                      {t('reservationSlots.requests.empty')}
                    </td>
                  </tr>
                ) : (
                  requests.map((slot) => (
                    <tr key={slot.id}>
                      <td>
                        <div className="slot-time-cell">
                          <strong>
                            {formatTime(slot.startDateTime)} - {formatTime(slot.endDateTime)}
                          </strong>
                          <span>{formatDate(slot.startDateTime)}</span>
                        </div>
                      </td>
                      <td>
                        <strong>
                          {slot.hasPendingPerson
                            ? slot.pendingPersonName
                            : slot.personName || '-'}
                        </strong>
                        {slot.hasPendingPerson && (
                          <span className="pending-badge">
                            {t('reservationSlots.requests.pendingBadge')}
                          </span>
                        )}
                      </td>
                      <td className="contact-cell">{contactOf(slot)}</td>
                      <td>{slot.examinationTypeName || '-'}</td>
                      <td>{slot.publicNote || '-'}</td>
                      <td>
                        <div className="action-stack">
                          <button className="success-button" onClick={() => handleConfirm(slot)}>
                            {t('reservationSlots.table.confirm')}
                          </button>
                          <button className="danger-button" onClick={() => handleReject(slot)}>
                            {t('reservationSlots.table.reject')}
                          </button>
                        </div>
                      </td>
                    </tr>
                  ))
                )}
              </tbody>
            </table>
          </div>
        </section>
      </main>
    </div>
  );
};

export default ReservationRequestsPage;

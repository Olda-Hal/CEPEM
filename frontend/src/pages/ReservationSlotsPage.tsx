import React, { useEffect, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useAuth } from '../contexts/AuthContext';
import { apiClient, ApiError } from '../utils/api';
import { hasRole, isAdmin } from '../utils/roles';
import {
  ReservationSlot,
  ReservationSlotStatus,
  UpdateReservationSlotRequest
} from '../types';
import './ReservationSlotsPage.css';
import './ReservationsShared.css';
import { useToast } from '../contexts/ToastContext';
import { BookingPanel } from '../components/reservations/BookingPanel';
import { ReservationPageHeader } from '../components/reservations/ReservationPageHeader';
import { SavedViews } from '../components/SavedViews';
import { useReservationContext, useReservationExaminationTypes } from '../hooks/useReservationContext';

const formatDate = (value: string) =>
  new Intl.DateTimeFormat('cs-CZ', { dateStyle: 'medium' }).format(new Date(value));

const formatTime = (value: string) =>
  new Intl.DateTimeFormat('cs-CZ', { hour: '2-digit', minute: '2-digit' }).format(new Date(value));

const createLocalDateTime = (dateValue: string, timeValue: string) =>
  new Date(`${dateValue}T${timeValue}:00`);

export const ReservationSlotsPage: React.FC = () => {
  const { user } = useAuth();
  const { t, i18n } = useTranslation();
  const toast = useToast();
  const queryClient = useQueryClient();

  const {
    hospitalId: selectedHospitalId,
    setHospitalId: setSelectedHospitalId,
    date: selectedDate,
    setDate: setSelectedDate,
    hospitals,
    hospitalsLoading
  } = useReservationContext();
  const { examinationTypes } = useReservationExaminationTypes(selectedHospitalId);

  const [selectedSlotId, setSelectedSlotId] = useState<number | null>(null);
  const [bookingModalOpen, setBookingModalOpen] = useState(false);

  const [editPublicNote, setEditPublicNote] = useState('');
  const [editInternalNote, setEditInternalNote] = useState('');
  const [editStatus, setEditStatus] = useState<ReservationSlotStatus>('AVAILABLE');
  const [editAllowedTypeIds, setEditAllowedTypeIds] = useState<number[]>([]);

  // Reservation slots belong to center/country administration: Center Admin
  // manages their own centers, Country Admin all centers in their countries.
  const canManageSlots =
    isAdmin(user) || hasRole(user, 'Center Admin') || hasRole(user, 'Country Admin');
  const canReviewSlots = canManageSlots;

  const slotsQuery = useQuery({
    queryKey: ['reservation-slots', selectedHospitalId, selectedDate, i18n.language],
    queryFn: async () => {
      const from = createLocalDateTime(selectedDate, '00:00');
      const to = new Date(from);
      to.setDate(to.getDate() + 1);
      return apiClient.get<ReservationSlot[]>(
        `/api/reservations/slots/hospital/${selectedHospitalId}?from=${encodeURIComponent(from.toISOString())}&to=${encodeURIComponent(to.toISOString())}&language=${encodeURIComponent(i18n.language)}`
      );
    },
    enabled: !!selectedHospitalId
  });

  const slots = slotsQuery.data ?? [];
  const loadingSlots = slotsQuery.isLoading || slotsQuery.isFetching;

  const dayStats = useMemo(() => {
    const counts = slots.reduce(
      (accumulator, slot) => {
        accumulator[slot.status] = (accumulator[slot.status] ?? 0) + 1;
        return accumulator;
      },
      {
        UNAVAILABLE: 0,
        AVAILABLE: 0,
        BLOCKED: 0,
        RESERVED: 0
      } as Record<ReservationSlotStatus, number>
    );

    return {
      total: slots.length,
      ...counts
    };
  }, [slots]);

  const sortedSlots = useMemo(
    () => [...slots].sort((left, right) => left.startDateTime.localeCompare(right.startDateTime)),
    [slots]
  );

  const selectedSlot = useMemo(
    () => sortedSlots.find((slot) => slot.id === selectedSlotId) ?? null,
    [sortedSlots, selectedSlotId]
  );

  const availableSlots = useMemo(
    () => sortedSlots.filter((slot) => slot.status === 'AVAILABLE'),
    [sortedSlots]
  );

  useEffect(() => {
    if (!selectedSlot) {
      setEditPublicNote('');
      setEditInternalNote('');
      setEditStatus('AVAILABLE');
      setEditAllowedTypeIds([]);
      setBookingModalOpen(false);
      return;
    }

    setEditPublicNote(selectedSlot.publicNote ?? '');
    setEditInternalNote(selectedSlot.internalNote ?? '');
    setEditStatus(selectedSlot.status);
    setEditAllowedTypeIds(
      selectedSlot.allowedExaminationTypes?.map((type) => type.id) ?? []
    );
  }, [selectedSlot]);

  // The selection must not survive the deletion of the selected slot.
  useEffect(() => {
    if (selectedSlotId && !slots.some((slot) => slot.id === selectedSlotId)) {
      setSelectedSlotId(null);
    }
  }, [slots, selectedSlotId]);

  const refreshSlots = async () => {
    await queryClient.invalidateQueries({
      queryKey: ['reservation-slots', selectedHospitalId, selectedDate]
    });
  };

  const handleOpenBooking = (slot: ReservationSlot) => {
    setSelectedSlotId(slot.id);
    setBookingModalOpen(true);
  };

  const handleOpenIntakeForm = async (slot: ReservationSlot) => {
    try {
      const link = await apiClient.post<{ intakePath: string }>(
        `/api/reservations/slots/${slot.id}/intake-link`,
        {}
      );
      window.open(`${window.location.origin}${link.intakePath}`, '_blank', 'noopener,noreferrer');
    } catch (error) {
      const errorMessage =
        error instanceof ApiError ? error.message : t('reservationSlots.errors.intakeLinkFailed');
      toast.error(errorMessage);
      console.error(t('reservationSlots.errors.intakeLinkFailed'), error);
    }
  };

  const handleDownloadPdf = async () => {
    if (!selectedHospitalId) {
      return;
    }

    try {
      const blob = await apiClient.getBlob(
        `/api/reservations/slots/hospital/${selectedHospitalId}/day-pdf?date=${encodeURIComponent(selectedDate)}&language=${encodeURIComponent(i18n.language)}`
      );
      const url = URL.createObjectURL(blob);
      const link = document.createElement('a');
      link.href = url;
      link.download = `rezervace-${selectedDate}.pdf`;
      document.body.appendChild(link);
      link.click();
      link.remove();
      URL.revokeObjectURL(url);
    } catch (error) {
      const errorMessage =
        error instanceof ApiError ? error.message : t('reservationSlots.errors.pdfFailed');
      toast.error(errorMessage);
      console.error(t('reservationSlots.errors.pdfFailed'), error);
    }
  };

  const handleUpdateSelectedSlot = async () => {
    if (!selectedSlotId) {
      return;
    }

    const request: UpdateReservationSlotRequest = {
      publicNote: editPublicNote,
      internalNote: editInternalNote,
      status: editStatus,
      allowedExaminationTypeIds: editAllowedTypeIds,
      language: i18n.language
    };

    try {
      await apiClient.put(`/api/reservations/slots/${selectedSlotId}`, request);
      await refreshSlots();
      toast.success(t('reservationSlots.messages.updatedSuccess'));
    } catch (error) {
      const errorMessage =
        error instanceof ApiError ? error.message : t('reservationSlots.errors.updateFailed');
      toast.error(errorMessage);
      console.error(t('reservationSlots.errors.updateFailed'), error);
    }
  };

  const handleReleaseSelectedSlot = async () => {
    if (!selectedSlotId) {
      return;
    }

    try {
      await apiClient.post(`/api/reservations/slots/${selectedSlotId}/release`);
      await refreshSlots();
      toast.success(t('reservationSlots.messages.releasedSuccess'));
    } catch (error) {
      const errorMessage =
        error instanceof ApiError ? error.message : t('reservationSlots.errors.releaseFailed');
      toast.error(errorMessage);
      console.error(t('reservationSlots.errors.releaseFailed'), error);
    }
  };

  const handleDeleteSelectedSlot = async () => {
    if (!selectedSlotId) {
      return;
    }

    if (!window.confirm(t('reservationSlots.messages.confirmDeleteSlot'))) {
      return;
    }

    try {
      await apiClient.delete(`/api/reservations/slots/${selectedSlotId}`);
      setSelectedSlotId(null);
      await refreshSlots();
      toast.success(t('reservationSlots.messages.deletedSuccess'));
    } catch (error) {
      const errorMessage =
        error instanceof ApiError ? error.message : t('reservationSlots.errors.deleteFailed');
      toast.error(errorMessage);
      console.error(t('reservationSlots.errors.deleteFailed'), error);
    }
  };

  const handleConfirmSlot = async (slotId: number) => {
    if (!user?.id) {
      toast.error(t('errors.userNotFound'));
      return;
    }

    try {
      await apiClient.post(`/api/reservations/slots/${slotId}/confirm`, {
        doctorId: user.id
      });
      await refreshSlots();
      toast.success(t('reservationSlots.messages.confirmedSuccess'));
    } catch (error) {
      const errorMessage =
        error instanceof ApiError ? error.message : t('reservationSlots.errors.confirmFailed');
      toast.error(errorMessage);
      console.error(t('reservationSlots.errors.confirmFailed'), error);
    }
  };

  const handleRejectSlot = async (slotId: number) => {
    try {
      await apiClient.post(`/api/reservations/slots/${slotId}/reject`);
      await refreshSlots();
      toast.success(t('reservationSlots.messages.rejectedSuccess'));
    } catch (error) {
      const errorMessage =
        error instanceof ApiError ? error.message : t('reservationSlots.errors.rejectFailed');
      toast.error(errorMessage);
      console.error(t('reservationSlots.errors.rejectFailed'), error);
    }
  };

  const formatAllowedTypes = (slot: ReservationSlot) => {
    const names = slot.allowedExaminationTypes?.map((type) => type.name).filter(Boolean) ?? [];
    return names.length > 0 ? names.join(', ') : t('reservationSlots.anyExaminationType');
  };

  const pendingContact = (slot: ReservationSlot) =>
    [slot.pendingPersonEmail, slot.pendingPersonPhoneNumber]
      .filter((value): value is string => Boolean(value && value.trim()))
      .join(' · ');

  return (
    <div className="reservation-slots-page">
      <ReservationPageHeader
        title={t('reservationSlots.pageTitles.overview')}
        description={t('reservationSlots.pageDescriptions.overview')}
      />

      <main className="reservation-slots-layout">
        <section className="panel reservation-toolbar">
          <label>
            <span>{t('reservationSlots.hospital')}</span>
            <select
              value={selectedHospitalId}
              onChange={(event) => setSelectedHospitalId(event.target.value)}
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
            <span>{t('reservationSlots.viewDay')}</span>
            <input
              type="date"
              value={selectedDate}
              onChange={(event) => setSelectedDate(event.target.value)}
            />
          </label>

          <div className="toolbar-actions">
            <button
              className="ghost-button"
              onClick={handleDownloadPdf}
              disabled={!selectedHospitalId}
            >
              {t('reservationSlots.toolbar.downloadPdf')}
            </button>
          </div>
        </section>

        <SavedViews
          surface="reservations"
          filters={{ hospitalId: selectedHospitalId, date: selectedDate }}
          onApply={(filters) => {
            if (typeof filters.hospitalId === 'string') {
              setSelectedHospitalId(filters.hospitalId);
            }
            if (typeof filters.date === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(filters.date)) {
              setSelectedDate(filters.date);
            }
          }}
        />

        <section className="stats-grid">
          <article className="stat-card">
            <span>{t('reservationSlots.stats.total')}</span>
            <strong>{dayStats.total}</strong>
          </article>
          <article className="stat-card available">
            <span>{t('reservationSlots.stats.available')}</span>
            <strong>{dayStats.AVAILABLE}</strong>
          </article>
          <article className="stat-card blocked">
            <span>{t('reservationSlots.stats.blocked')}</span>
            <strong>{dayStats.BLOCKED}</strong>
          </article>
          <article className="stat-card reserved">
            <span>{t('reservationSlots.stats.reserved')}</span>
            <strong>{dayStats.RESERVED}</strong>
          </article>
        </section>

        <section className="panel table-panel">
          <div className="panel-header">
            <h3>{t('reservationSlots.overview.title')}</h3>
            <p>
              {loadingSlots
                ? t('reservationSlots.overview.loading')
                : t('reservationSlots.overview.loaded', {
                    count: sortedSlots.length,
                    day: formatDate(`${selectedDate}T00:00:00`)
                  })}
            </p>
          </div>

          <div className="slots-table-wrapper">
            <table className="slots-table">
              <thead>
                <tr>
                  <th>{t('reservationSlots.table.time')}</th>
                  <th>{t('reservationSlots.table.status')}</th>
                  <th>{t('reservationSlots.table.patient')}</th>
                  <th>{t('reservationSlots.table.examination')}</th>
                  <th>{t('reservationSlots.table.allowedTypes')}</th>
                  <th>{t('reservationSlots.table.publicNote')}</th>
                  {canReviewSlots && <th>{t('reservationSlots.table.internalNote')}</th>}
                  <th>{t('reservationSlots.table.actions')}</th>
                </tr>
              </thead>
              <tbody>
                {loadingSlots && sortedSlots.length === 0 ? (
                  Array.from({ length: 5 }).map((_, index) => (
                    <tr
                      key={`skel-${index}`}
                      className="skeleton-row"
                      data-testid="slots-skeleton-row"
                    >
                      <td colSpan={canReviewSlots ? 8 : 7}>
                        <div className="skeleton-line" />
                      </td>
                    </tr>
                  ))
                ) : sortedSlots.length === 0 ? (
                  <tr>
                    <td colSpan={canReviewSlots ? 8 : 7} className="empty-row">
                      {t('reservationSlots.table.noSlots')}
                    </td>
                  </tr>
                ) : (
                  sortedSlots.flatMap((slot) => {
                    const slotRow = (
                      <tr
                        key={slot.id}
                        className={selectedSlotId === slot.id ? 'selected-row' : ''}
                      >
                        <td>
                          <div className="slot-time-cell">
                            <strong>
                              {formatTime(slot.startDateTime)} - {formatTime(slot.endDateTime)}
                            </strong>
                            <span>{formatDate(slot.startDateTime)}</span>
                          </div>
                        </td>
                        <td>
                          <span className={`status-badge status-${slot.status.toLowerCase()}`}>
                            {t(`reservationSlots.status.${slot.status.toLowerCase()}`)}
                          </span>
                        </td>
                        <td>
                          {slot.hasPendingPerson ? (
                            <>
                              <strong>{slot.pendingPersonName}</strong>
                              <span className="pending-badge">
                                {t('reservationSlots.requests.pendingBadge')}
                              </span>
                              {pendingContact(slot) && (
                                <span className="pending-contact">{pendingContact(slot)}</span>
                              )}
                            </>
                          ) : (
                            slot.personName || '-'
                          )}
                        </td>
                        <td>{slot.examinationTypeName || '-'}</td>
                        <td className="allowed-types-cell">{formatAllowedTypes(slot)}</td>
                        <td>{slot.publicNote || '-'}</td>
                        {canReviewSlots && <td>{slot.internalNote || '-'}</td>}
                        <td>
                          <div className="action-stack">
                            {slot.status === 'AVAILABLE' && (
                              <button
                                className="ghost-button"
                                onClick={() => handleOpenBooking(slot)}
                              >
                                {t('reservationSlots.table.block')}
                              </button>
                            )}

                            <button className="ghost-button" onClick={() => setSelectedSlotId(slot.id)}>
                              {t('reservationSlots.table.edit')}
                            </button>

                            {slot.personId &&
                              (slot.status === 'BLOCKED' || slot.status === 'RESERVED') && (
                                <button
                                  className="ghost-button"
                                  onClick={() => handleOpenIntakeForm(slot)}
                                >
                                  {t('reservationSlots.table.openIntake')}
                                </button>
                              )}

                            {canReviewSlots && slot.status === 'BLOCKED' && (
                              <>
                                <button
                                  className="success-button"
                                  onClick={() => handleConfirmSlot(slot.id)}
                                >
                                  {t('reservationSlots.table.confirm')}
                                </button>
                                <button
                                  className="danger-button"
                                  onClick={() => handleRejectSlot(slot.id)}
                                >
                                  {t('reservationSlots.table.reject')}
                                </button>
                              </>
                            )}
                          </div>
                        </td>
                      </tr>
                    );

                    if (selectedSlotId !== slot.id) {
                      return [slotRow];
                    }

                    return [
                      slotRow,
                      <tr key={`${slot.id}-editor`} className="slot-editor-row">
                        <td colSpan={canReviewSlots ? 8 : 7} className="slot-editor-cell">
                          <div className="slot-editor">
                            <div className="panel-header">
                              <h3>{t('reservationSlots.editor.title')}</h3>
                              <p>{t('reservationSlots.editor.description')}</p>
                            </div>

                            <div className="selected-slot-banner">
                              <strong>
                                {formatDate(slot.startDateTime)} · {formatTime(slot.startDateTime)}{' '}
                                - {formatTime(slot.endDateTime)}
                              </strong>
                              <span>
                                {t(`reservationSlots.status.${slot.status.toLowerCase()}`)}
                              </span>
                            </div>

                            <div className="form-grid">
                              <label className="full-width">
                                <span>{t('reservationSlots.editor.publicNote')}</span>
                                <textarea
                                  value={editPublicNote}
                                  onChange={(event) => setEditPublicNote(event.target.value)}
                                  rows={3}
                                />
                              </label>
                              <label className="full-width">
                                <span>{t('reservationSlots.editor.internalNote')}</span>
                                <textarea
                                  value={editInternalNote}
                                  onChange={(event) => setEditInternalNote(event.target.value)}
                                  rows={3}
                                />
                              </label>
                              <label>
                                <span>{t('reservationSlots.editor.status')}</span>
                                <select
                                  value={editStatus}
                                  onChange={(event) =>
                                    setEditStatus(event.target.value as ReservationSlotStatus)
                                  }
                                >
                                  <option value="AVAILABLE">
                                    {t('reservationSlots.status.available')}
                                  </option>
                                  <option value="UNAVAILABLE">
                                    {t('reservationSlots.status.unavailable')}
                                  </option>
                                  {/* Booked states require a patient (and a doctor
                                      for RESERVED); the API rejects them otherwise. */}
                                  {(slot.personId || slot.hasPendingPerson) && (
                                    <option value="BLOCKED">
                                      {t('reservationSlots.status.blocked')}
                                    </option>
                                  )}
                                  {slot.personId && slot.doctorId && (
                                    <option value="RESERVED">
                                      {t('reservationSlots.status.reserved')}
                                    </option>
                                  )}
                                </select>
                              </label>
                              <div className="full-width">
                                <span>{t('reservationSlots.editor.allowedTypes')}</span>
                                <p className="booking-hint">
                                  {t('reservationSlots.editor.allowedTypesHint')}
                                </p>
                                <div className="allowed-type-list">
                                  {examinationTypes.map((type) => (
                                    <label key={type.id} className="allowed-type-option">
                                      <input
                                        type="checkbox"
                                        checked={editAllowedTypeIds.includes(type.id)}
                                        onChange={(event) =>
                                          setEditAllowedTypeIds((current) =>
                                            event.target.checked
                                              ? [...current, type.id]
                                              : current.filter((id) => id !== type.id)
                                          )
                                        }
                                      />
                                      <span>{type.name}</span>
                                    </label>
                                  ))}
                                </div>
                              </div>
                            </div>

                            <div className="action-stack slot-editor-actions">
                              <button className="success-button" onClick={handleUpdateSelectedSlot}>
                                {t('reservationSlots.editor.saveButton')}
                              </button>
                              {(slot.status === 'BLOCKED' || slot.status === 'RESERVED') && (
                                <button
                                  className="ghost-button"
                                  onClick={handleReleaseSelectedSlot}
                                >
                                  {t('reservationSlots.editor.releaseButton')}
                                </button>
                              )}
                              <button className="danger-button" onClick={handleDeleteSelectedSlot}>
                                {t('reservationSlots.editor.deleteButton')}
                              </button>
                            </div>
                          </div>
                        </td>
                      </tr>
                    ];
                  })
                )}
              </tbody>
            </table>
          </div>
        </section>

        {bookingModalOpen && selectedSlot && selectedSlot.status === 'AVAILABLE' && (
          <div
            className="reservation-modal-overlay"
            role="presentation"
            onMouseDown={(event) => {
              if (event.target === event.currentTarget) {
                setBookingModalOpen(false);
              }
            }}
          >
            <div className="reservation-modal" role="dialog" aria-modal="true">
              <button
                type="button"
                className="reservation-modal-close"
                onClick={() => setBookingModalOpen(false)}
                aria-label={t('common.close')}
              >
                ×
              </button>
              <BookingPanel
                selectedSlot={selectedSlot}
                selectedSlotId={selectedSlotId}
                isSlotAvailable={availableSlots.some((slot) => slot.id === selectedSlotId)}
                examinationTypes={examinationTypes}
                onBookingCleared={() => setBookingModalOpen(false)}
                onSlotsChanged={async () => {
                  setBookingModalOpen(false);
                  await refreshSlots();
                }}
              />
            </div>
          </div>
        )}
      </main>
    </div>
  );
};

export default ReservationSlotsPage;

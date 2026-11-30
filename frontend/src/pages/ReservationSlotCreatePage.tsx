import React from 'react';
import { useNavigate } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { ReservationPageHeader } from '../components/reservations/ReservationPageHeader';
import { SlotGenerationPanel } from '../components/reservations/SlotGenerationPanel';
import {
  reservationSearch,
  useReservationContext,
  useReservationExaminationTypes
} from '../hooks/useReservationContext';
import './ReservationSlotsPage.css';
import './ReservationsShared.css';

export const ReservationSlotCreatePage: React.FC = () => {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { hospitalId, setHospitalId, date, setDate, hospitals, hospitalsLoading } =
    useReservationContext();
  const { examinationTypes } = useReservationExaminationTypes(hospitalId);

  return (
    <div className="reservation-slots-page">
      <ReservationPageHeader
        title={t('reservationSlots.pageTitles.create')}
        description={t('reservationSlots.pageDescriptions.create')}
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
            <span>{t('reservationSlots.viewDay')}</span>
            <input type="date" value={date} onChange={(event) => setDate(event.target.value)} />
          </label>
        </section>

        {hospitalId ? (
          <SlotGenerationPanel
            hospitalId={hospitalId}
            defaultDate={date}
            examinationTypes={examinationTypes}
            onGenerated={async (generatedDate) => {
              navigate(`/reservations${reservationSearch(hospitalId, generatedDate)}`);
            }}
          />
        ) : (
          <p className="booking-hint">{t('reservationSlots.errors.selectHospitalFirst')}</p>
        )}
      </main>
    </div>
  );
};

export default ReservationSlotCreatePage;

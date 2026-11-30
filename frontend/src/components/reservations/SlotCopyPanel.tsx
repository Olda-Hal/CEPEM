import React, { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { apiClient, ApiError } from '../../utils/api';
import { useToast } from '../../contexts/ToastContext';
import { CopyReservationSlotsDayRequest } from '../../types';

interface SlotCopyPanelProps {
  hospitalId: string;
  targetDate: string;
  onTargetDateChange: (value: string) => void;
  onCopied: (date: string) => void | Promise<void>;
}

/** Copies all slots from a source day to the selected target day. */
export const SlotCopyPanel: React.FC<SlotCopyPanelProps> = ({
  hospitalId,
  targetDate,
  onTargetDateChange,
  onCopied
}) => {
  const { t } = useTranslation();
  const toast = useToast();
  const [sourceDate, setSourceDate] = useState(targetDate);
  const [preserveStatus, setPreserveStatus] = useState(false);

  useEffect(() => {
    setSourceDate(targetDate);
  }, [targetDate]);

  const handleCopyDaySlots = async () => {
    if (!hospitalId) {
      toast.error(t('reservationSlots.errors.selectHospitalFirst'));
      return;
    }

    if (!sourceDate || !targetDate) {
      toast.error(t('reservationSlots.errors.selectCopyDates'));
      return;
    }

    const request: CopyReservationSlotsDayRequest = {
      sourceDate,
      targetDate,
      preserveStatus
    };

    try {
      await apiClient.post(`/api/reservations/slots/hospital/${hospitalId}/copy-day`, request);
      await onCopied(targetDate);
      toast.success(t('reservationSlots.messages.copySuccess'));
    } catch (error) {
      const errorMessage =
        error instanceof ApiError ? error.message : t('reservationSlots.errors.copyFailed');
      toast.error(errorMessage);
      console.error(t('reservationSlots.errors.copyFailed'), error);
    }
  };

  return (
    <article className="panel form-panel">
      <div className="panel-header">
        <h3>{t('reservationSlots.copy.title')}</h3>
        <p>{t('reservationSlots.copy.description')}</p>
      </div>

      <div className="form-grid">
        <label>
          <span>{t('reservationSlots.copy.sourceDate')}</span>
          <input
            type="date"
            value={sourceDate}
            onChange={(event) => setSourceDate(event.target.value)}
          />
        </label>
        <label>
          <span>{t('reservationSlots.copy.targetDate')}</span>
          <input
            type="date"
            value={targetDate}
            onChange={(event) => onTargetDateChange(event.target.value)}
          />
        </label>
        <label className="full-width" style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
          <input
            type="checkbox"
            checked={preserveStatus}
            onChange={(event) => setPreserveStatus(event.target.checked)}
          />
          <span>{t('reservationSlots.copy.preserveStatus')}</span>
        </label>
      </div>

      <button className="primary-button" onClick={handleCopyDaySlots} disabled={!hospitalId}>
        {t('reservationSlots.copy.button')}
      </button>
    </article>
  );
};

export default SlotCopyPanel;

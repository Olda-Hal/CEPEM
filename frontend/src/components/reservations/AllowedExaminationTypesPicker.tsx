import React from 'react';
import { useTranslation } from 'react-i18next';
import { ExaminationType } from '../../types';
import './AllowedExaminationTypesPicker.css';

interface AllowedExaminationTypesPickerProps {
  options: ExaminationType[];
  selectedIds: number[];
  onChange: (selectedIds: number[]) => void;
  label: string;
  hint: string;
}

/**
 * Checkbox picker for the examination types a reservation slot may offer.
 * Empty selection means "any type allowed". Kept in one component so the
 * create form and the slot editor stay aligned and behave identically.
 */
export const AllowedExaminationTypesPicker: React.FC<AllowedExaminationTypesPickerProps> = ({
  options,
  selectedIds,
  onChange,
  label,
  hint
}) => {
  const { t } = useTranslation();

  const knownIds = new Set(options.map((option) => option.id));
  const selectedCount = selectedIds.filter((id) => knownIds.has(id)).length;
  const allSelected = options.length > 0 && selectedCount === options.length;

  const toggle = (id: number) => {
    if (selectedIds.includes(id)) {
      onChange(selectedIds.filter((selectedId) => selectedId !== id));
    } else {
      onChange([...selectedIds, id]);
    }
  };

  return (
    <div className="allowed-types-picker">
      <div className="allowed-types-heading-row">
        <span className="allowed-types-heading">{label}</span>
        {options.length > 0 && (
          <span className="allowed-types-count">
            {t('reservationSlots.allowedTypesCounter', {
              selected: selectedCount,
              total: options.length
            })}
          </span>
        )}
      </div>
      <p className="booking-hint">{hint}</p>

      {options.length === 0 ? (
        <p className="allowed-types-empty">{t('reservationSlots.noExaminationTypes')}</p>
      ) : (
        <>
          <div className="allowed-types-actions">
            <button
              type="button"
              onClick={() => onChange(options.map((option) => option.id))}
              disabled={allSelected}
            >
              {t('reservationSlots.selectAllTypes')}
            </button>
            <button type="button" onClick={() => onChange([])} disabled={selectedCount === 0}>
              {t('reservationSlots.clearTypes')}
            </button>
          </div>

          <div className="allowed-type-list" role="group" aria-label={label}>
            {options.map((option) => (
              <label key={option.id} className="allowed-type-option">
                <input
                  type="checkbox"
                  checked={selectedIds.includes(option.id)}
                  onChange={() => toggle(option.id)}
                />
                <span>{option.name}</span>
              </label>
            ))}
          </div>
        </>
      )}
    </div>
  );
};

export default AllowedExaminationTypesPicker;

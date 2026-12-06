import { useEffect, useMemo } from 'react';
import { useSearchParams } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { apiClient } from '../utils/api';
import type { ExaminationType, Hospital } from '../types';

export const formatLocalDate = (date: Date): string => {
  const year = date.getFullYear();
  const month = String(date.getMonth() + 1).padStart(2, '0');
  const day = String(date.getDate()).padStart(2, '0');
  return `${year}-${month}-${day}`;
};

export const localToday = (): string => formatLocalDate(new Date());

export const addDaysToDateKey = (dateKey: string, days: number): string => {
  const [year = 1970, month = 1, day = 1] = dateKey.split('-').map(Number);
  const date = new Date(year, month - 1, day);
  date.setDate(date.getDate() + days);
  return formatLocalDate(date);
};

export const reservationSearch = (hospitalId: string, date?: string): string => {
  const params = new URLSearchParams();
  if (hospitalId) {
    params.set('hospitalId', hospitalId);
  }
  if (date) {
    params.set('date', date);
  }
  const query = params.toString();
  return query ? `?${query}` : '';
};

/**
 * The reservations section keeps the chosen centre and day in the URL so all
 * sub-pages (overview, requests, create, copy) share the same context.
 */
export function useReservationSelection(defaultDate = localToday()) {
  const [params, setParams] = useSearchParams();
  const hospitalId = params.get('hospitalId') ?? '';
  const date = params.get('date') ?? defaultDate;

  const setParam = (key: string, value: string) => {
    const next = new URLSearchParams(params);
    if (value) {
      next.set(key, value);
    } else {
      next.delete(key);
    }
    setParams(next, { replace: true });
  };

  return {
    hospitalId,
    date,
    setHospitalId: (value: string) => setParam('hospitalId', value),
    setDate: (value: string) => setParam('date', value)
  };
}

export function useReservationHospitals() {
  return useQuery({
    queryKey: ['reservation-hospitals'],
    queryFn: () => apiClient.get<Hospital[]>('/api/hospitals')
  });
}

export function useReservationContext() {
  const selection = useReservationSelection();
  const hospitalsQuery = useReservationHospitals();
  const hospitals = hospitalsQuery.data ?? [];

  useEffect(() => {
    const firstHospital = hospitals[0];
    if (!selection.hospitalId && firstHospital) {
      selection.setHospitalId(String(firstHospital.id));
    }
    // Only the first hospital is auto-selected; the setter is recreated each render.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [selection.hospitalId, hospitals]);

  return {
    ...selection,
    hospitals,
    hospitalsLoading: hospitalsQuery.isLoading
  };
}

/**
 * A slot may narrow the centre's list. When the centre has no configured
 * types yet, the global catalogue is the fallback.
 */
export function useReservationExaminationTypes(hospitalId: string) {
  const { i18n } = useTranslation();

  const globalTypes = useQuery({
    queryKey: ['reservation-examination-types', i18n.language],
    queryFn: () =>
      apiClient
        .get<ExaminationType[]>(
          `/api/examinationtypes?language=${encodeURIComponent(i18n.language)}`
        )
        .catch(() => [] as ExaminationType[])
  });

  const hospitalTypes = useQuery({
    queryKey: ['hospital-examination-types', hospitalId, i18n.language],
    queryFn: () =>
      apiClient
        .get<ExaminationType[]>(
          `/api/hospitals/${hospitalId}/examination-types?language=${encodeURIComponent(i18n.language)}`
        )
        .catch(() => [] as ExaminationType[]),
    enabled: !!hospitalId
  });

  const examinationTypes = useMemo(() => {
    const hospital = hospitalTypes.data ?? [];
    const source = hospital.length > 0 ? hospital : (globalTypes.data ?? []);
    // A malformed translation would render as an empty checkbox. Drop empty
    // and duplicate entries so every row has a visible, unique label.
    const seen = new Set<number>();
    return source.filter((type) => {
      if (!type || !Number.isFinite(type.id) || seen.has(type.id)) {
        return false;
      }
      if (typeof type.name !== 'string' || type.name.trim().length === 0) {
        return false;
      }
      seen.add(type.id);
      return true;
    });
  }, [hospitalTypes.data, globalTypes.data]);

  return {
    examinationTypes,
    isLoading: hospitalTypes.isLoading || globalTypes.isLoading
  };
}

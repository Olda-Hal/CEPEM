import React from 'react';
import { NavLink, useLocation } from 'react-router-dom';
import { useTranslation } from 'react-i18next';

const ITEMS = [
  { to: '/reservations', labelKey: 'reservationSlots.nav.overview', end: true },
  { to: '/reservations/requests', labelKey: 'reservationSlots.nav.requests' },
  { to: '/reservations/create', labelKey: 'reservationSlots.nav.create' },
  { to: '/reservations/copy', labelKey: 'reservationSlots.nav.copy' }
];

/** Sub-navigation for the reservation section; keeps the centre/day filters. */
export const ReservationSubNav: React.FC = () => {
  const { t } = useTranslation();
  const location = useLocation();

  return (
    <nav className="reservation-subnav" aria-label={t('reservationSlots.nav.label')}>
      {ITEMS.map((item) => (
        <NavLink
          key={item.to}
          to={{ pathname: item.to, search: location.search }}
          end={item.end}
          className={({ isActive }) => (isActive ? 'active' : undefined)}
        >
          {t(item.labelKey)}
        </NavLink>
      ))}
    </nav>
  );
};

export default ReservationSubNav;

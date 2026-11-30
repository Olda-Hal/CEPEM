import React from 'react';
import { ReservationSubNav } from './ReservationSubNav';

interface ReservationPageHeaderProps {
  title: string;
  description?: string;
}

export const ReservationPageHeader: React.FC<ReservationPageHeaderProps> = ({
  title,
  description
}) => (
  <header className="reservation-page-header">
    <div>
      <h1 className="page-title">{title}</h1>
      {description && <p className="reservation-page-description">{description}</p>}
    </div>
    <ReservationSubNav />
  </header>
);

export default ReservationPageHeader;

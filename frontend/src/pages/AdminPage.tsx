import React from 'react';
import { Link } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import {
  MdAdminPanelSettings,
  MdAssignment,
  MdBarChart,
  MdMailOutline,
  MdMedicalServices,
  MdMonitorHeart,
  MdPrivacyTip,
  MdQueryStats,
  MdScience,
  MdSms
} from 'react-icons/md';
import { useAuth } from '../contexts/AuthContext';
import { isAdmin, isSysAdmin } from '../utils/roles';
import './AdministrationPage.css';

interface AdminMenuItem {
  key: string;
  to: string;
  icon: React.ReactNode;
  titleKey: string;
  descriptionKey: string;
  allowed: boolean;
}

/**
 * System-level admin area: audit log, monitoring, test dashboard, role
 * management and service health. Tiles are filtered by what the signed-in
 * user may open.
 */
const AdminPage: React.FC = () => {
  const { t } = useTranslation();
  const { user } = useAuth();

  // The "Admin" role gets the operator entries only; system tools stay SysAdmin.
  const adminAreaOnly = isSysAdmin(user);
  const operatorAccess = isAdmin(user);

  const items: AdminMenuItem[] = [
    {
      key: 'monitoring',
      to: '/admin/monitoring',
      icon: <MdQueryStats size={28} />,
      titleKey: 'adminPage.monitoringTitle',
      descriptionKey: 'adminPage.monitoringDescription',
      allowed: adminAreaOnly
    },
    {
      key: 'audit-log',
      to: '/admin/activity-log',
      icon: <MdAssignment size={28} />,
      titleKey: 'adminPage.auditLogTitle',
      descriptionKey: 'adminPage.auditLogDescription',
      allowed: adminAreaOnly
    },
    {
      key: 'email-log',
      to: '/admin/email-log',
      icon: <MdMailOutline size={28} />,
      titleKey: 'adminPage.emailLogTitle',
      descriptionKey: 'adminPage.emailLogDescription',
      allowed: adminAreaOnly
    },
    {
      key: 'communication',
      to: '/admin/communication',
      icon: <MdSms size={28} />,
      titleKey: 'adminPage.communicationTitle',
      descriptionKey: 'adminPage.communicationDescription',
      allowed: operatorAccess
    },
    {
      key: 'examination-types',
      to: '/admin/examination-types',
      icon: <MdMedicalServices size={28} />,
      titleKey: 'adminPage.examinationTypesTitle',
      descriptionKey: 'adminPage.examinationTypesDescription',
      allowed: operatorAccess
    },
    {
      key: 'gdpr',
      to: '/admin/gdpr',
      icon: <MdPrivacyTip size={28} />,
      titleKey: 'adminPage.gdprTitle',
      descriptionKey: 'adminPage.gdprDescription',
      allowed: operatorAccess
    },
    {
      key: 'analytics',
      to: '/admin/analytics',
      icon: <MdBarChart size={28} />,
      titleKey: 'adminPage.analyticsTitle',
      descriptionKey: 'adminPage.analyticsDescription',
      allowed: operatorAccess
    },
    {
      key: 'tests',
      to: '/tests',
      icon: <MdScience size={28} />,
      titleKey: 'adminPage.testsTitle',
      descriptionKey: 'adminPage.testsDescription',
      allowed: adminAreaOnly
    },
    {
      key: 'roles',
      to: '/admin/roles',
      icon: <MdAdminPanelSettings size={28} />,
      titleKey: 'adminPage.rolesTitle',
      descriptionKey: 'adminPage.rolesDescription',
      allowed: adminAreaOnly
    },
    {
      key: 'health',
      to: '/admin/health',
      icon: <MdMonitorHeart size={28} />,
      titleKey: 'adminPage.healthTitle',
      descriptionKey: 'adminPage.healthDescription',
      allowed: adminAreaOnly
    }
  ].filter((item) => item.allowed);

  return (
    <div className="administration-page">
      <h1 className="page-title">{t('adminPage.title')}</h1>
      <p className="page-lead">{t('adminPage.lead')}</p>

      {items.length > 0 ? (
        <div className="administration-menu">
          {items.map((item) => (
            <Link key={item.key} to={item.to} className="administration-menu-item">
              <span className="administration-menu-icon">{item.icon}</span>
              <span className="administration-menu-text">
                <strong>{t(item.titleKey)}</strong>
                <small>{t(item.descriptionKey)}</small>
              </span>
              <span className="administration-menu-chevron">›</span>
            </Link>
          ))}
        </div>
      ) : (
        <p className="page-lead">{t('adminPage.noAccess')}</p>
      )}
    </div>
  );
};

export default AdminPage;

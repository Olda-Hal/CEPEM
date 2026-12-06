import React, { useCallback, useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { MdAdd, MdDeleteOutline, MdEdit, MdOutlineMedicalServices } from 'react-icons/md';
import { apiClient, ApiError } from '../utils/api';
import { useToast } from '../contexts/ToastContext';
import './AdminExaminationTypesPage.css';

interface ExaminationTypeCatalogueItem {
  id: number;
  name: string;
  en: string;
  cs?: string | null;
  nl?: string | null;
}

interface ExaminationTypeForm {
  en: string;
  cs: string;
  nl: string;
}

const emptyForm: ExaminationTypeForm = { en: '', cs: '', nl: '' };

/**
 * Admin catalogue of examination types. These are the options available in
 * the center configuration ("povolená vyšetření") and in public reservations.
 * Removing a type is refused by the API while reservations or centers still
 * reference it; the page surfaces that message instead of hiding the action.
 */
const AdminExaminationTypesPage: React.FC = () => {
  const { t, i18n } = useTranslation();
  const toast = useToast();

  const [items, setItems] = useState<ExaminationTypeCatalogueItem[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const [deletingId, setDeletingId] = useState<number | null>(null);

  const [createForm, setCreateForm] = useState<ExaminationTypeForm>(emptyForm);
  const [editingId, setEditingId] = useState<number | null>(null);
  const [editForm, setEditForm] = useState<ExaminationTypeForm>(emptyForm);

  const errorMessage = (err: unknown, fallback: string) =>
    err instanceof ApiError && err.message ? err.message : fallback;

  const loadItems = useCallback(async () => {
    try {
      setLoading(true);
      const data = await apiClient.get<ExaminationTypeCatalogueItem[]>(
        `/api/examinationtypes?language=${encodeURIComponent(i18n.language)}`
      );
      setItems(data);
      setError(null);
    } catch (err) {
      console.error('Error loading examination types', err);
      setError(t('adminExaminationTypes.loadFailed'));
    } finally {
      setLoading(false);
    }
  }, [i18n.language, t]);

  useEffect(() => {
    void loadItems();
  }, [loadItems]);

  const handleCreate = async (event: React.FormEvent) => {
    event.preventDefault();
    if (!createForm.en.trim()) {
      setError(t('adminExaminationTypes.nameEnRequired'));
      return;
    }

    setSaving(true);
    setError(null);
    try {
      await apiClient.post('/api/examinationtypes', {
        en: createForm.en.trim(),
        cs: createForm.cs.trim() || null,
        nl: createForm.nl.trim() || null
      });
      setCreateForm(emptyForm);
      toast.success(t('adminExaminationTypes.created'));
      await loadItems();
    } catch (err) {
      console.error('Error creating examination type', err);
      setError(errorMessage(err, t('adminExaminationTypes.createFailed')));
    } finally {
      setSaving(false);
    }
  };

  const startEdit = (item: ExaminationTypeCatalogueItem) => {
    setEditingId(item.id);
    setEditForm({ en: item.en ?? '', cs: item.cs ?? '', nl: item.nl ?? '' });
    setError(null);
  };

  const cancelEdit = () => {
    setEditingId(null);
    setEditForm(emptyForm);
  };

  const handleUpdate = async (event: React.FormEvent) => {
    event.preventDefault();
    if (editingId == null) return;
    if (!editForm.en.trim()) {
      setError(t('adminExaminationTypes.nameEnRequired'));
      return;
    }

    setSaving(true);
    setError(null);
    try {
      await apiClient.put(`/api/examinationtypes/${editingId}`, {
        en: editForm.en.trim(),
        cs: editForm.cs.trim() || null,
        nl: editForm.nl.trim() || null
      });
      cancelEdit();
      toast.success(t('adminExaminationTypes.updated'));
      await loadItems();
    } catch (err) {
      console.error('Error updating examination type', err);
      setError(errorMessage(err, t('adminExaminationTypes.updateFailed')));
    } finally {
      setSaving(false);
    }
  };

  const handleDelete = async (item: ExaminationTypeCatalogueItem) => {
    if (!window.confirm(t('adminExaminationTypes.confirmDelete'))) {
      return;
    }

    setDeletingId(item.id);
    setError(null);
    try {
      await apiClient.delete(`/api/examinationtypes/${item.id}`);
      toast.success(t('adminExaminationTypes.deleted'));
      await loadItems();
    } catch (err) {
      console.error('Error deleting examination type', err);
      setError(errorMessage(err, t('adminExaminationTypes.deleteFailed')));
    } finally {
      setDeletingId(null);
    }
  };

  const renderFormFields = (
    form: ExaminationTypeForm,
    onChange: (next: ExaminationTypeForm) => void
  ) => (
    <div className="examination-type-fields">
      <label>
        <span>{t('adminExaminationTypes.nameEn')} *</span>
        <input
          value={form.en}
          onChange={(event) => onChange({ ...form, en: event.target.value })}
          required
        />
      </label>
      <label>
        <span>{t('adminExaminationTypes.nameCs')}</span>
        <input
          value={form.cs}
          onChange={(event) => onChange({ ...form, cs: event.target.value })}
        />
      </label>
      <label>
        <span>{t('adminExaminationTypes.nameNl')}</span>
        <input
          value={form.nl}
          onChange={(event) => onChange({ ...form, nl: event.target.value })}
        />
      </label>
    </div>
  );

  return (
    <div className="admin-examination-types-page">
      <div className="page-heading">
        <div>
          <h1 className="page-title">{t('adminExaminationTypes.title')}</h1>
          <p className="page-lead">{t('adminExaminationTypes.lead')}</p>
        </div>
        <span className="examination-types-count">
          <MdOutlineMedicalServices size={18} />
          {items.length}
        </span>
      </div>

      {error && <div className="alert alert-error">{error}</div>}

      <section className="examination-types-card">
        <h2>{t('adminExaminationTypes.addTitle')}</h2>
        <form className="examination-type-form" onSubmit={handleCreate}>
          {renderFormFields(createForm, setCreateForm)}
          <button type="submit" className="btn btn-primary" disabled={saving}>
            <MdAdd size={18} />
            {t('adminExaminationTypes.create')}
          </button>
        </form>
      </section>

      <section className="examination-types-card">
        <h2>{t('adminExaminationTypes.title')}</h2>
        <p className="examination-types-hint">{t('adminExaminationTypes.inUseHint')}</p>

        {loading && <p className="examination-types-empty">{t('adminExaminationTypes.loading')}</p>}

        {!loading && items.length === 0 && (
          <p className="examination-types-empty">{t('adminExaminationTypes.empty')}</p>
        )}

        {!loading && items.length > 0 && (
          <ul className="examination-types-list">
            {items.map((item) => (
              <li key={item.id} className="examination-type-row">
                {editingId === item.id ? (
                  <form className="examination-type-edit" onSubmit={handleUpdate}>
                    {renderFormFields(editForm, setEditForm)}
                    <div className="examination-type-actions">
                      <button type="button" className="btn btn-secondary" onClick={cancelEdit}>
                        {t('adminExaminationTypes.cancel')}
                      </button>
                      <button type="submit" className="btn btn-primary" disabled={saving}>
                        {t('adminExaminationTypes.save')}
                      </button>
                    </div>
                  </form>
                ) : (
                  <>
                    <div className="examination-type-info">
                      <strong>{item.name}</strong>
                      <span className="examination-type-translations">
                        {t('adminExaminationTypes.nameEn')}: {item.en || '—'} ·{' '}
                        {t('adminExaminationTypes.nameCs')}: {item.cs || '—'} ·{' '}
                        {t('adminExaminationTypes.nameNl')}: {item.nl || '—'}
                      </span>
                    </div>
                    <div className="examination-type-actions">
                      <button
                        type="button"
                        className="btn btn-secondary"
                        onClick={() => startEdit(item)}
                      >
                        <MdEdit size={16} />
                        {t('adminExaminationTypes.edit')}
                      </button>
                      <button
                        type="button"
                        className="btn btn-danger"
                        onClick={() => void handleDelete(item)}
                        disabled={deletingId === item.id}
                      >
                        <MdDeleteOutline size={16} />
                        {t('adminExaminationTypes.delete')}
                      </button>
                    </div>
                  </>
                )}
              </li>
            ))}
          </ul>
        )}
      </section>
    </div>
  );
};

export default AdminExaminationTypesPage;

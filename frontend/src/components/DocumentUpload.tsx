import BaseModal from './BaseModal';
import CameraCaptureModal from './patient/CameraCaptureModal';
import React, { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import './DocumentUpload.css';

interface DocumentUploadProps {
  onUpload: (file: File) => void;
  onCancel: () => void;
}

const MAX_FILE_SIZE_MB = 10;
const MAX_FILE_SIZE_BYTES = MAX_FILE_SIZE_MB * 1024 * 1024;
const IMAGE_EXTENSIONS = /\.(jpe?g|png|gif|bmp|tiff?|webp)$/i;
// Only formats the backend can validate by magic bytes; e.g. HEIC is not
// accepted and would otherwise fail after the upload.
const IMAGE_MIME_TYPES = new Set([
  'image/jpeg',
  'image/jpg',
  'image/png',
  'image/gif',
  'image/bmp',
  'image/tiff',
  'image/webp'
]);

export const DocumentUpload: React.FC<DocumentUploadProps> = ({ onUpload, onCancel }) => {
  const { t } = useTranslation();
  const fileInputRef = useRef<HTMLInputElement>(null);
  const [selectedFile, setSelectedFile] = useState<File | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [uploadSource, setUploadSource] = useState<'file' | 'scanner' | 'camera' | null>(null);
  const [showCamera, setShowCamera] = useState(false);

  const handleFileSelect = (event: React.ChangeEvent<HTMLInputElement>) => {
    const file = event.target.files?.[0];
    if (!file) return;

    validateAndSetFile(file);
  };

  const validateAndSetFile = (file: File) => {
    setError(null);

    const isTdb = file.name.toLowerCase().endsWith('.tdb');
    const isImage = file.type ? IMAGE_MIME_TYPES.has(file.type) : IMAGE_EXTENSIONS.test(file.name);
    if (file.type !== 'application/pdf' && !isTdb && !isImage) {
      setError(t('patients.documents.errors.mustBePdfImageOrTdb'));
      return;
    }

    if (file.size > MAX_FILE_SIZE_BYTES) {
      setError(t('patients.documents.errors.fileTooLarge', { maxSize: MAX_FILE_SIZE_MB }));
      return;
    }

    setSelectedFile(file);
  };

  // The camera produces a JPEG blob; wrap it in a File so it travels through
  // the same validation and upload path as a picked file.
  const handleCameraCapture = (blob: Blob) => {
    const timestamp = new Date().toISOString().replace(/[:.]/g, '-');
    const file = new File([blob], `fotografie-${timestamp}.jpg`, { type: 'image/jpeg' });
    setShowCamera(false);
    setUploadSource('camera');
    validateAndSetFile(file);
  };

  const handleScanDocument = async () => {
    try {
      // Check if Web TWAIN or scanner API is available
      // For now, we'll simulate scanner support with file picker
      // In production, integrate with a scanner library like Dynamsoft Web TWAIN
      if (fileInputRef.current) {
        fileInputRef.current.click();
        setUploadSource('scanner');
      }
    } catch (err) {
      console.error('Error accessing scanner:', err);
      setError(t('patients.documents.errors.scannerNotAvailable'));
    }
  };

  const handleFileUpload = () => {
    if (fileInputRef.current) {
      fileInputRef.current.click();
      setUploadSource('file');
    }
  };

  const handleConfirmUpload = () => {
    if (selectedFile) {
      onUpload(selectedFile);
    }
  };

  const formatFileSize = (bytes: number): string => {
    if (bytes < 1024) return bytes + ' B';
    if (bytes < 1024 * 1024) return (bytes / 1024).toFixed(2) + ' KB';
    return (bytes / (1024 * 1024)).toFixed(2) + ' MB';
  };

  return (
    <>
      {!showCamera && (
        <BaseModal
          title={t('patients.documents.uploadDocument')}
          onClose={onCancel}
          contentClassName="document-upload-modal"
        >
          <div className="document-upload-body">
            {error && (
              <div className="error-message">
                <svg viewBox="0 0 24 24" width="20" height="20">
                  <path d="M12 2C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zm1 15h-2v-2h2v2zm0-4h-2V7h2v6z" />
                </svg>
                {error}
              </div>
            )}

            {!selectedFile ? (
              <div className="upload-options">
                <div className="upload-option-description">
                  <p>{t('patients.documents.selectUploadMethod')}</p>
                  <p className="file-limits">
                    {t('patients.documents.fileRequirements', { maxSize: MAX_FILE_SIZE_MB })}
                  </p>
                </div>

                <div className="upload-buttons">
                  <button className="upload-option-button" onClick={handleScanDocument}>
                    <svg viewBox="0 0 24 24" width="48" height="48">
                      <path d="M19.8 10.7L4.2 5l-.7 1.9L17.6 12H5c-1.1 0-2 .9-2 2v4c0 1.1.9 2 2 2h14c1.1 0 2-.9 2-2v-5.5c0-.8-.5-1.6-1.2-1.8zM19 18H5v-4h14v4zM6 15h2v2H6v-2z" />
                    </svg>
                    <span>{t('patients.documents.scanDocument')}</span>
                  </button>

                  <button
                    className="upload-option-button"
                    onClick={() => setShowCamera(true)}
                    type="button"
                  >
                    <svg viewBox="0 0 24 24" width="48" height="48">
                      <path d="M9 2L7.17 4H4c-1.1 0-2 .9-2 2v12c0 1.1.9 2 2 2h16c1.1 0 2-.9 2-2V6c0-1.1-.9-2-2-2h-3.17L15 2H9zm3 15c-2.76 0-5-2.24-5-5s2.24-5 5-5 5 2.24 5 5-2.24 5-5 5zm0-8c-1.65 0-3 1.35-3 3s1.35 3 3 3 3-1.35 3-3-1.35-3-3-3z" />
                    </svg>
                    <span>{t('patients.documents.takePhoto')}</span>
                  </button>

                  <button className="upload-option-button" onClick={handleFileUpload}>
                    <svg viewBox="0 0 24 24" width="48" height="48">
                      <path d="M9 16h6v-6h4l-7-7-7 7h4zm-4 2h14v2H5z" />
                    </svg>
                    <span>{t('patients.documents.uploadFile')}</span>
                  </button>
                </div>

                <input
                  ref={fileInputRef}
                  type="file"
                  accept=".pdf,.tdb,application/pdf,image/jpeg,image/png,image/gif,image/bmp,image/tiff,image/webp"
                  onChange={handleFileSelect}
                  style={{ display: 'none' }}
                />
              </div>
            ) : (
              <div className="file-preview">
                <div className="file-info">
                  <svg viewBox="0 0 24 24" width="48" height="48" className="pdf-icon">
                    <path d="M14 2H6c-1.1 0-2 .9-2 2v16c0 1.1.9 2 2 2h12c1.1 0 2-.9 2-2V8l-6-6zM6 20V4h7v5h5v11H6z" />
                  </svg>
                  <div className="file-details">
                    <h3>{selectedFile.name}</h3>
                    <p>{formatFileSize(selectedFile.size)}</p>
                    <p className="upload-method">
                      {uploadSource === 'scanner'
                        ? t('patients.documents.scannedDocument')
                        : uploadSource === 'camera'
                          ? t('patients.documents.photoTaken')
                          : t('patients.documents.uploadedFile')}
                    </p>
                  </div>
                </div>

                <div className="preview-actions">
                  <button className="button-secondary" onClick={() => setSelectedFile(null)}>
                    {t('common.cancel')}
                  </button>
                  <button className="button-primary" onClick={handleConfirmUpload}>
                    {t('patients.documents.confirmUpload')}
                  </button>
                </div>
              </div>
            )}
          </div>
        </BaseModal>
      )}

      {showCamera && (
        <CameraCaptureModal
          onClose={() => setShowCamera(false)}
          onCapture={handleCameraCapture}
          facingMode="environment"
          title={t('patients.documents.takePhoto')}
        />
      )}
    </>
  );
};

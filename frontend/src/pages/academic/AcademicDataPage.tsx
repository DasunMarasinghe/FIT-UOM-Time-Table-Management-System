import { useSearchParams } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import SubjectsTab from './SubjectsTab'
import '../coordinator/CoordinatorPages.css'
import '../common/SharedPages.css'
import './AcademicPages.css'

const tabs = [
  { key: 'subjects', label: 'Subjects' },
  { key: 'batches', label: 'Batches' },
  { key: 'programmes', label: 'Degree Programmes' },
] as const

type TabKey = (typeof tabs)[number]['key']

/** Figma 13 "Academic Data": subjects, batches and degree programmes, one tab each. */
export default function AcademicDataPage() {
  const { token } = useAuth()
  const [params, setParams] = useSearchParams()
  const tab: TabKey = tabs.find((t) => t.key === params.get('tab'))?.key ?? 'subjects'

  return (
    <>
      <PageHeader title="Academic Data" subtitle="Maintain subjects, batches and degree programmes" />

      <div className="page-body coord-page">
        <nav className="coord-card acad-tabs" aria-label="Academic data">
          {tabs.map((t) => (
            <button
              key={t.key}
              type="button"
              className={`acad-tab${t.key === tab ? ' acad-tab-active' : ''}`}
              aria-current={t.key === tab ? 'page' : undefined}
              onClick={() => setParams({ tab: t.key })}
            >
              {t.label}
            </button>
          ))}
        </nav>

        {token && tab === 'subjects' && <SubjectsTab token={token} />}
        {tab !== 'subjects' && (
          <section className="coord-card">
            <p className="coord-muted">This tab is being built.</p>
          </section>
        )}

        <section className="coord-card" aria-labelledby="related-title">
          <h2 id="related-title" className="acad-related-title">
            Related academic records
          </h2>
          <p className="coord-muted acad-related-text">
            Batch records include degree programme, academic year and batch size. Degree programmes
            organise the associated batches and subjects.
          </p>
        </section>
      </div>
    </>
  )
}

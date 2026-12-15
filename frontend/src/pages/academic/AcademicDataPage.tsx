import { useSearchParams } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import PageHeader from '../../components/layout/PageHeader'
import BatchesTab from './BatchesTab'
import ProgrammesTab from './ProgrammesTab'
import SubjectsTab from './SubjectsTab'
import '../coordinator/CoordinatorPages.css'
import '../common/SharedPages.css'
import './AcademicPages.css'

/** Each tab is one Figma screen: its header, its card and its note at the bottom. */
const tabs = [
  {
    key: 'subjects',
    label: 'Subjects',
    title: 'Academic Data',
    subtitle: 'Maintain subjects, batches and degree programmes',
    noteTitle: 'Related academic records',
    note:
      'Batch records include degree programme, academic year and batch size. Degree programmes ' +
      'organise the associated batches and subjects.',
  },
  {
    key: 'batches',
    label: 'Batches',
    title: 'Student Batches',
    subtitle: 'Maintain batch size, programme and academic year',
    noteTitle: 'Scheduling capacity',
    note: 'The batch size is checked against hall capacity whenever a session is created or changed.',
  },
  {
    key: 'programmes',
    label: 'Degree Programmes',
    title: 'Degree Programmes',
    subtitle: 'Maintain programmes and their associated student batches',
    noteTitle: 'Programme records',
    note:
      'Programme and batch records provide the academic context used in timetable and subject ' +
      'allocation views.',
  },
] as const

/** Figma 13 "Academic Data", 34 "Student Batches" and 35 "Degree Programmes", one tab each. */
export default function AcademicDataPage() {
  const { token } = useAuth()
  const [params, setParams] = useSearchParams()
  const tab = tabs.find((t) => t.key === params.get('tab')) ?? tabs[0]

  return (
    <>
      <PageHeader title={tab.title} subtitle={tab.subtitle} />

      <div className="page-body coord-page">
        <nav className="coord-card acad-tabs" aria-label="Academic data">
          {tabs.map((t) => (
            <button
              key={t.key}
              type="button"
              className={`acad-tab${t.key === tab.key ? ' acad-tab-active' : ''}`}
              aria-current={t.key === tab.key ? 'page' : undefined}
              onClick={() => setParams({ tab: t.key })}
            >
              {t.label}
            </button>
          ))}
        </nav>

        {token && tab.key === 'subjects' && <SubjectsTab token={token} />}
        {token && tab.key === 'batches' && <BatchesTab token={token} />}
        {token && tab.key === 'programmes' && <ProgrammesTab token={token} />}

        <section className="coord-card" aria-labelledby="note-title">
          <h2 id="note-title" className="acad-related-title">
            {tab.noteTitle}
          </h2>
          <p className="coord-muted acad-related-text">{tab.note}</p>
        </section>
      </div>
    </>
  )
}

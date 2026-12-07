import PageHeader from '../../components/layout/PageHeader'

interface ComingSoonPageProps {
  title: string
}

export default function ComingSoonPage({ title }: ComingSoonPageProps) {
  return (
    <>
      <PageHeader title={title} />
      <div className="page-body">
        <p>This page is not built yet.</p>
      </div>
    </>
  )
}

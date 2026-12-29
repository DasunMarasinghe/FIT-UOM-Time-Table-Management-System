export const PAGE_SIZE = 10

interface Props {
  total: number
  page: number
  onChange: (page: number) => void
  label: string
}

export default function Pagination({ total, page, onChange, label }: Props) {
  const pages = Math.ceil(total / PAGE_SIZE)
  if (pages <= 1) return null

  return (
    <nav className="list-pagination" aria-label={label}>
      <span aria-live="polite">
        {(page - 1) * PAGE_SIZE + 1}?{Math.min(page * PAGE_SIZE, total)} of {total}
      </span>
      <button type="button" disabled={page === 1} onClick={() => onChange(page - 1)}>Previous</button>
      <label>
        Page{' '}
        <select value={page} onChange={(event) => onChange(Number(event.target.value))}>
          {Array.from({ length: pages }, (_, i) => <option key={i} value={i + 1}>{i + 1}</option>)}
        </select>
        {' '}of {pages}
      </label>
      <button type="button" disabled={page === pages} onClick={() => onChange(page + 1)}>Next</button>
    </nav>
  )
}

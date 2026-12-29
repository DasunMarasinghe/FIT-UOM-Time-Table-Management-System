import { useState } from 'react'
import { PAGE_SIZE } from './Pagination'

/** Keep the current page only while the ordered set of records stays the same. */
export function usePagedRows<T>(items: T[] | null | undefined, rowId: (row: T) => string) {
  const rows = items ?? []
  const key = JSON.stringify(rows.map(rowId))
  const [selection, setSelection] = useState({ key, page: 1 })
  const page = selection.key === key ? selection.page : 1
  const start = (page - 1) * PAGE_SIZE
  return {
    rows: rows.slice(start, start + PAGE_SIZE),
    pagination: { total: rows.length, page, onChange: (next: number) => setSelection({ key, page: next }) },
  }
}

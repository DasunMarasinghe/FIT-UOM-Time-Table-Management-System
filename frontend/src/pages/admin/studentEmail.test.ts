import { describe, expect, it } from 'vitest'
import { missesBatchYear, suggestStudentEmail } from './studentEmail'

describe('student email addresses', () => {
  it.each(['M.M.D.I. Marasinghe', 'M M D I Marasinghe', 'MMDI Marasinghe', ' m. m. d. i. marasinghe '])(
    'suggests surname, initials and batch year for "%s"',
    (name) => expect(suggestStudentEmail(name, 2024)).toBe('marasinghemmdi24@uom.lk'),
  )

  it('uses the first letters of full first names', () =>
    expect(suggestStudentEmail('Kamal Ruwan Perera', 2025)).toBe('pererakr25@uom.lk'))

  it('suggests nothing without a surname and initials', () => {
    expect(suggestStudentEmail('Marasinghe', 2024)).toBeNull()
    expect(suggestStudentEmail('', 2024)).toBeNull()
  })

  it('notices a missing or different batch year', () => {
    expect(missesBatchYear('marasinghemmdi24@uom.lk', 2024)).toBe(false)
    expect(missesBatchYear('marasinghemmdi23@uom.lk', 2024)).toBe(true)
    expect(missesBatchYear('thanujas@uom.lk', 2024)).toBe(true)
    expect(missesBatchYear('', 2024)).toBe(false)
  })
})

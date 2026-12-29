import { describe, expect, it } from 'vitest'
import { missesBatchYear, suggestStudentEmail } from './studentEmail'

describe('student email addresses', () => {
  it.each(['A.B. Example', 'A B Example', 'AB Example', ' a. b. example '])(
    'suggests surname, initials and batch year for "%s"',
    (name) => expect(suggestStudentEmail(name, 2024)).toBe('exampleab24@uom.lk'),
  )

  it('uses the first letters of full first names', () =>
    expect(suggestStudentEmail('Kamal Ruwan Perera', 2025)).toBe('pererakr25@uom.lk'))

  it('suggests nothing without a surname and initials', () => {
    expect(suggestStudentEmail('Example', 2024)).toBeNull()
    expect(suggestStudentEmail('', 2024)).toBeNull()
  })

  it('notices a missing or different batch year', () => {
    expect(missesBatchYear('exampleab24@uom.lk', 2024)).toBe(false)
    expect(missesBatchYear('exampleab23@uom.lk', 2024)).toBe(true)
    expect(missesBatchYear('thanujas@uom.lk', 2024)).toBe(true)
    expect(missesBatchYear('', 2024)).toBe(false)
  })
})

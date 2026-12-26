/** Everyone signs in with this address. The API checks it ("Accounts:EmailDomain"). */
export const EMAIL_DOMAIN = 'uom.lk'

/** The two digits at the end of a student's email name: 2024 -> "24". */
const yearDigits = (intakeYear: number) => String(intakeYear % 100).padStart(2, '0')

/**
 * The usual student address: surname, initials, intake year, e.g.
 * "M.M.D.I. Marasinghe" in a 2024 batch -> marasinghemmdi24@uom.lk.
 * Only a suggestion: the university may give people with the same name another address.
 * Staff addresses follow no fixed pattern, so there is none for them.
 */
export function suggestStudentEmail(fullName: string, intakeYear: number): string | null {
  // "M.M.D.I. Marasinghe", "M M D I Marasinghe" and "MMDI Marasinghe" mean the same.
  const words = fullName.split(/[\s.]+/).filter(Boolean)
  const surname = words.pop()
  if (!surname || surname.length < 2 || words.length === 0) return null

  const initials = words.map((w) => (w.length > 1 && w === w.toUpperCase() ? w : w.charAt(0))).join('')
  const name = `${surname}${initials}`.toLowerCase().replace(/[^a-z]/g, '')
  return name ? `${name}${yearDigits(intakeYear)}@${EMAIL_DOMAIN}` : null
}

/** True when the name part does not end with the batch year. A warning only: there are exceptions. */
export function missesBatchYear(email: string, intakeYear: number) {
  const [name, domain] = email.trim().split('@')
  return Boolean(name && domain) && !name.endsWith(yearDigits(intakeYear))
}

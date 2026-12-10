/** Shown to a lecturer whose account is not linked to a lecturer record yet. */
export default function NotLinkedNotice() {
  return (
    <section className="coord-card" aria-label="Account not linked">
      <h2 className="coord-card-title">Your account is not linked to a lecturer record yet</h2>
      <p className="coord-muted">
        Your classes appear here once the administrator links your account to your lecturer
        record in Users &amp; Access. Please contact the administrator.
      </p>
    </section>
  )
}

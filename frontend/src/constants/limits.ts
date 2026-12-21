// Input limits. They mirror the API's validators (backend Domain/Common/TextLimits.cs and
// InputLimits.cs), so a form stops where the API would refuse. Change both together.

/** A reason, purpose or comment a person types. */
export const REASON_MAX_LENGTH = 500

/** A short note, e.g. why a lecturer is unavailable. */
export const NOTE_MAX_LENGTH = 300

/** Most seats, students or items: a hall's capacity, a batch's size, equipment quantity. */
export const MAX_COUNT = 1000

/** Most teaching hours in one week. */
export const MAX_WEEKLY_HOURS = 40

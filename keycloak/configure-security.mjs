// Run locally with Node 24 from the project root for an already imported development realm.
import { readFileSync } from 'node:fs'
import { parseEnv } from 'node:util'

const env = parseEnv(readFileSync('.env', 'utf8'))
const base = env.KEYCLOAK_URL || 'http://localhost:8180'
if (!/^http:\/\/localhost:\d+$/.test(base)) throw Error('Use the local Keycloak console URL.')
const auth = await fetch(base + '/realms/master/protocol/openid-connect/token', {
  method: 'POST', redirect: 'error',
  body: new URLSearchParams({
    client_id: 'admin-cli', grant_type: 'password', username: env.KEYCLOAK_ADMIN || 'admin',
    password: env.KEYCLOAK_ADMIN_PASSWORD,
  }),
})
if (!auth.ok) throw Error('Keycloak administrator sign-in failed.')
const token = (await auth.json()).access_token
async function request(path, method = 'GET', body) {
  const response = await fetch(base + '/admin/realms/fit-timetable' + path, {
    method, redirect: 'error', body: JSON.stringify(body),
    headers: { Authorization: 'Bearer ' + token, 'Content-Type': 'application/json' },
  })
  if (!response.ok) throw Error(method + ' ' + path + ' returned ' + response.status)
  if (response.status !== 204) return response.json()
}

const [client] = await request('/clients?clientId=timetable-api')
const [management] = await request('/clients?clientId=realm-management')
const account = await request('/clients/' + client.id + '/service-account-user')
const roles = await request('/clients/' + management.id + '/roles')
const additions = roles.filter(r => ['view-events', 'view-clients'].includes(r.name))
if (additions.length !== 2) throw Error('Expected management roles are missing.')
await request('/users/' + account.id + '/role-mappings/clients/' + management.id, 'POST', additions)
await request('/clients/' + client.id + '/scope-mappings/clients/' + management.id, 'POST', additions)
await request('/events/config', 'PUT', {
  ...await request('/events/config'), eventsEnabled: true, eventsExpiration: 2592000,
  enabledEventTypes: ['LOGIN', 'LOGIN_ERROR', 'LOGOUT', 'VERIFY_EMAIL', 'RESET_PASSWORD', 'UPDATE_PASSWORD'],
})
await request('', 'PUT', { verifyEmail: true, resetPasswordAllowed: true })
const realm = await request('')
console.log({events: realm.eventsEnabled, verification: realm.verifyEmail,
  recovery: realm.resetPasswordAllowed, smtpConfigured: Boolean(realm.smtpServer?.host)})

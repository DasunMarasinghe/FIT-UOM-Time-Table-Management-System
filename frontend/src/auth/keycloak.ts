import Keycloak from 'keycloak-js'
import type { AuthConfig } from '../services/authService'

type KeycloakConfig = Extract<AuthConfig, { mode: 'keycloak' }>

let keycloak: Keycloak | null = null
let started: Promise<boolean> | null = null

/**
 * Starts the Keycloak adapter once per page (React may run effects twice in development).
 * It finishes a sign-in when Keycloak has just sent the browser back here. With
 * checkSession = true it also asks Keycloak whether the person is still signed in there,
 * which briefly visits Keycloak; we only do that for people who signed in before.
 * Tokens stay in memory only, never in localStorage.
 */
export function startKeycloak(config: KeycloakConfig, checkSession: boolean) {
  if (!keycloak) {
    keycloak = new Keycloak({
      url: config.keycloakUrl,
      realm: config.realm,
      clientId: config.clientId,
    })
  }

  started ??= keycloak.init({
    onLoad: checkSession ? 'check-sso' : undefined,
    pkceMethod: 'S256',
    checkLoginIframe: false,
  })

  return { keycloak, authenticated: started }
}

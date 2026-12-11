// The specs check Bulgarian text. CI starts the app with Localization__DefaultCulture=bg,
// so no culture cookie is needed (cy.setCookie before the first visit crashed Chrome runs).

// The test account comes from the environment, never from the code:
// CYPRESS_TEST_USER_EMAIL / CYPRESS_TEST_USER_PASSWORD, or a local cypress.env.json (git-ignored).
Cypress.Commands.add('testUser', () => {
  const email = Cypress.env('TEST_USER_EMAIL')
  const password = Cypress.env('TEST_USER_PASSWORD')

  if (!email || !password) {
    throw new Error(
      'Set CYPRESS_TEST_USER_EMAIL and CYPRESS_TEST_USER_PASSWORD, or create cypress.env.json from cypress.env.example.json',
    )
  }

  return cy.wrap({ email, password }, { log: false })
})

Cypress.Commands.add('useBulgarian', () => {
  cy.setCookie('.AspNetCore.Culture', 'c%3Dbg%7Cuic%3Dbg')
})

Cypress.Commands.add('login', (email, password) => {
  cy.visit('/login')
  cy.useBulgarian()
  cy.reload()
  cy.get('input[name="Email"]').should('be.visible').type(email)
  cy.get('input[name="Password"]').should('be.visible').type(password, { log: false })
  // Submit the login form itself, not the first form on the page (e.g. the language toggle)
  cy.get('input[name="Email"]').closest('form').submit()
})
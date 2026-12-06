// The specs check Bulgarian text, but the site opens in English by default.
// Pin the UI language with ASP.NET Core's culture cookie before visiting a page.
Cypress.Commands.add('useCulture', (code = Cypress.env('CULTURE') || 'bg') => {
  const { hostname } = new URL(Cypress.config('baseUrl'))
  cy.setCookie('.AspNetCore.Culture', encodeURIComponent(`c=${code}|uic=${code}`), { domain: hostname })
})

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

Cypress.Commands.add('login', (email, password) => {
  cy.useCulture()
  cy.visit('/login')
  cy.get('input[name="Email"]').should('be.visible').type(email)
  cy.get('input[name="Password"]').should('be.visible').type(password, { log: false })
  // Submit the login form itself, not the first form on the page (e.g. the language toggle)
  cy.get('input[name="Email"]').closest('form').submit()
})

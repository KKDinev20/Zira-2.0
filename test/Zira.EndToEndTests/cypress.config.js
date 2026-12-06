const { defineConfig } = require('cypress')

module.exports = defineConfig({
  e2e: {
    // Local default; CI can override it with the CYPRESS_BASE_URL environment variable
    baseUrl: 'http://localhost:5148',
    defaultCommandTimeout: 10000,
    supportFile: 'cypress/support/e2e.js',
    specPattern: 'cypress/e2e/**/*.cy.js',
    video: false,
    screenshotOnRunFailure: true,
  },
})

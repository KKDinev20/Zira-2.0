describe('Authentication', () => {
  // An id that doesn't belong to the test user (and doesn't need to exist)
  const foreignTransactionId = '6febe36d-0b35-4087-8120-e6fb48a6f3d2'

  // No cy.clearCookies()/cy.clearLocalStorage() here: Cypress already clears both between tests,
  // and calling them before the first visit crashed the run in CI ("* is not a valid URL").
  beforeEach(() => {
    cy.useCulture()
  })

  const loginAsTestUser = () =>
    cy.testUser().then(({ email, password }) => {
      cy.login(email, password)
      cy.location('pathname').should('not.include', '/login')
    })

  describe('Login', () => {
    it('allows valid user to login', () => {
      loginAsTestUser()
      cy.contains('Добре дошъл отново').should('be.visible')
    })

    it('shows error for invalid credentials', () => {
      cy.testUser().then(({ email }) => {
        cy.login(email, 'wrongpassword')
      })
      cy.contains('Имейлът или паролата не съвпадат').should('be.visible')
    })
  })

  describe('Personal Data Protection', () => {
    it('should not expose personal data in page source', () => {
      loginAsTestUser()
      cy.visit('/dashboard')

      cy.testUser().then(({ password }) => {
        cy.document().then((doc) => {
          expect(doc.documentElement.innerHTML).not.to.include(password)
        })
      })
    })
  })

  describe('Authorization Checks', () => {
    it('rejects a POST without an anti-forgery token with 400', () => {
      loginAsTestUser()

      cy.request({
        method: 'POST',
        url: `/delete-transaction/${foreignTransactionId}`,
        failOnStatusCode: false,
        followRedirect: false,
      }).then((response) => {
        expect(response.status).to.eq(400)
      })
    })

    it('should not expose other users\' transactions', () => {
      loginAsTestUser()

      cy.request({
        method: 'GET',
        url: '/transactions',
        failOnStatusCode: false,
      }).then((response) => {
        expect(response.status).to.eq(200)
        expect(response.body).to.not.include(foreignTransactionId)
      })
    })
  })

  describe('Protected Routes', () => {
    it('requires authentication', () => {
      cy.visit('/dashboard', { failOnStatusCode: false })
      cy.url().should('include', '/login')
    })

    it('allows access after login', () => {
      loginAsTestUser()
      cy.visit('/dashboard')
      cy.contains('Добре дошъл отново').should('be.visible')
    })
  })
})

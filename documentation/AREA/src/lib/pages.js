export const userSections = [{ title: 'Introduction' }, { title: 'Using AREA' }];

export const developerSections = [
  { title: 'Architecture' },
  { title: 'Technical stack' },
  { title: 'Planning' },
  { title: 'Decision records' }
];

export const userPages = [
  { title: 'About AREA', path: '/user/about', section: 0 },
  { title: 'Getting started', path: '/user/getting-started', section: 1 }
];

export const developerPages = [
  { title: 'System architecture', path: '/developer/architecture', section: 0 },
  { title: 'Database model', path: '/developer/database', section: 0 },
  { title: 'Token security and OAuth2', path: '/developer/security', section: 0 },
  { title: 'Identity and delegated credentials', path: '/developer/identity', section: 0 },

  { title: 'Back end', path: '/developer/backend', section: 1 },
  { title: 'Web front end', path: '/developer/frontend', section: 1 },
  { title: 'Mobile client', path: '/developer/mobile', section: 1 },
  { title: 'Persistence', path: '/developer/persistence', section: 1 },
  { title: 'Technical choices', path: '/developer/technical-choices', section: 1 },

  { title: 'Roadmap', path: '/developer/roadmap', section: 2 },
  { title: 'Changes since the plan', path: '/developer/plan-changes', section: 2 },
  { title: 'Sprints', path: '/developer/sprints', section: 2 },
  { title: 'Sprint 1', path: '/developer/sprint-01', section: 2 },
  { title: 'Sprint 2', path: '/developer/sprint-02', section: 2 },
  { title: 'Sprint 3', path: '/developer/sprint-03', section: 2 },
  { title: 'Sprint 3 review', path: '/developer/sprint-03-review', section: 2 },
  { title: 'Additional features', path: '/developer/additional-features', section: 2 },

  { title: 'Decision records', path: '/developer/decisions', section: 3 },
  { title: 'Connectors (ADR 01)', path: '/developer/adr-connectors', section: 3 },
  { title: 'Workflow storage (ADR 02)', path: '/developer/adr-workflow-storage', section: 3 },
  { title: 'Engine execution (ADR 03)', path: '/developer/adr-engine', section: 3 },
  { title: 'Graph execution (ADR 04)', path: '/developer/adr-engine-graph', section: 3 },
  { title: 'Builder form (ADR 05)', path: '/developer/adr-builder-form', section: 3 },
  { title: 'Service catalogue (ADR 06)', path: '/developer/adr-catalogue', section: 3 },
  { title: 'Save-time validation (ADR 07)', path: '/developer/adr-workflow-storage-validation', section: 3 }
];

export const allPages = [...userPages, ...developerPages];

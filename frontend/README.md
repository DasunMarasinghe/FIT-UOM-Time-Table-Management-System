# Frontend: FIT UOM Timetable Management System

React 19 + TypeScript, built with Vite. Tests use Vitest and Testing Library.

## Run it

Requirements: Node.js 24. The backend API must be running on http://localhost:5289 (see the main README).

```bash
npm ci          # install packages (once, or after package.json changes)
npm run dev     # http://localhost:5173, forwards /api to the backend
npm test        # run all tests
npm run lint    # check code style
npm run build   # production build in dist/
```

## Folders (`src/`)

| Folder | What goes in it |
|---|---|
| `auth/` | Signed-in user state, `roles.ts`, and `ProtectedRoute` (only lets allowed roles in) |
| `components/layout/` | The app shell: sidebar, page header, and the menu for each role (`navigation.ts`) |
| `pages/auth/` | Sign-in page |
| `pages/common/` | Pages every role uses; they show the right version for the signed-in role |
| `pages/admin/`, `pages/student/` | Pages for one role. Add `pages/lecturer/`, `pages/coordinator/` the same way |
| `routes/AppRoutes.tsx` | Every route and which roles may open it |
| `services/` | Calls to the backend API, one file per area (`authService.ts`, `usersService.ts`, ...) |
| `test/` | Test setup and shared test helpers |

A page keeps its CSS and its test next to it, e.g. `UsersPage.tsx`, `UsersPage.css`, `UsersPage.test.tsx`.

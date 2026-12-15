// Academic data (Member 2): departments, subjects, batches, degree programmes, lecturers,
// semesters and calendar events. Backend: Controllers/Academic/AcademicControllers.cs.
// Errors come back as ApiError (see apiClient.ts): code "DUPLICATE" or "IN_USE" on 409,
// and per-field messages on 400.

import { apiCall } from './apiClient'

interface Paged<T> {
  items: T[]
  total: number
}

/** Every page of a list (the API returns at most 100 a page). */
async function all<T>(token: string, path: string, params: Record<string, string> = {}) {
  const items: T[] = []
  for (let page = 1; ; page++) {
    const query = new URLSearchParams({ ...params, page: String(page), pageSize: '100' })
    const result = await apiCall<Paged<T>>(`${path}?${query}`, token)
    items.push(...result.items)
    if (items.length >= result.total || result.items.length === 0) return items
  }
}

const byCode = <T extends { code: string }>(items: T[]) =>
  [...items].sort((a, b) => a.code.localeCompare(b.code))

// ---------- Departments ----------

export interface Department {
  id: string
  code: string
  name: string
}

export async function listDepartments(token: string) {
  return byCode(await all<Department>(token, '/api/v1/departments'))
}

// ---------- Subjects ----------

export interface Subject {
  id: string
  code: string
  name: string
  departmentId: string
  departmentCode: string
  credits: number
  weeklyHours: number
}

export interface SubjectRequest {
  code: string
  name: string
  departmentId: string
  credits: number
  weeklyHours: number
}

export async function listSubjects(
  token: string,
  filters: { search?: string; departmentId?: string } = {},
) {
  const params: Record<string, string> = {}
  if (filters.search?.trim()) params.search = filters.search.trim()
  if (filters.departmentId) params.departmentId = filters.departmentId
  return byCode(await all<Subject>(token, '/api/v1/subjects', params))
}

export const createSubject = (token: string, request: SubjectRequest) =>
  apiCall<Subject>('/api/v1/subjects', token, { method: 'POST', body: request })

export const updateSubject = (token: string, id: string, request: SubjectRequest) =>
  apiCall<Subject>(`/api/v1/subjects/${id}`, token, { method: 'PUT', body: request })

export const deleteSubject = (token: string, id: string) =>
  apiCall<void>(`/api/v1/subjects/${id}`, token, { method: 'DELETE' })

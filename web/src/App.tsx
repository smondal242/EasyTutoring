import { Navigate, Route, Routes } from 'react-router-dom'
import { useMe } from './hooks'
import { Loading } from './ui'
import Login from './pages/Login'
import Landing from './pages/Landing'
import Platform from './pages/Platform'
import TenantLayout from './pages/TenantLayout'
import Home from './pages/Home'
import ClassesPage from './pages/ClassesPage'
import NewClass from './pages/NewClass'
import Families from './pages/Families'
import Fees from './pages/Fees'
import Venues from './pages/Venues'
import Subjects from './pages/Subjects'
import Notifications from './pages/Notifications'
import Learn from './pages/Learn'
import Report from './pages/Report'
import { MyClasses } from './pages/teach/TeachHome'
import TeachClass from './pages/teach/TeachClass'
import WrapUp from './pages/teach/WrapUp'
import Curricula, { CurriculumEditor } from './pages/teach/Curricula'

export default function App() {
  const me = useMe()
  if (me.isLoading) return <Loading />

  return (
    <Routes>
      <Route path="/login" element={me.data ? <Navigate to="/" replace /> : <Login />} />
      {!me.data ? (
        <Route path="*" element={<Navigate to="/login" replace />} />
      ) : (
        <>
          <Route path="/" element={<Landing />} />
          <Route path="/platform" element={me.data.isPlatformAdmin ? <Platform /> : <Navigate to="/" replace />} />
          {/* Static routes (/login, /platform) outrank the dynamic /:slug, so a centre slug can never shadow them.
              The API refuses those names as slugs (Core/Rules/SlugRules.cs). */}
          <Route path="/:slug" element={<TenantLayout />}>
            <Route index element={<Home />} />
            <Route path="classes" element={<ClassesPage />} />
            <Route path="classes/new" element={<NewClass />} />
            <Route path="classes/:id/edit" element={<NewClass />} />
            <Route path="families" element={<Families />} />
            <Route path="fees" element={<Fees />} />
            <Route path="venues" element={<Venues />} />
            <Route path="subjects" element={<Subjects />} />
            <Route path="notifications" element={<Notifications />} />
            <Route path="teach" element={<MyClasses />} />
            <Route path="teach/:id" element={<TeachClass />} />
            <Route path="teach/:id/lessons/:sessionId" element={<WrapUp />} />
            <Route path="curricula" element={<Curricula />} />
            <Route path="curricula/new" element={<CurriculumEditor />} />
            <Route path="curricula/:id" element={<CurriculumEditor />} />
            <Route path="learn/:seriesId/:studentId" element={<Learn />} />
            <Route path="report/:seriesId/:studentId" element={<Report />} />
          </Route>
          <Route path="*" element={<Navigate to="/" replace />} />
        </>
      )}
    </Routes>
  )
}

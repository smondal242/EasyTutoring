import { useNavigate, useParams } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { ArrowLeft, Printer } from 'lucide-react'
import { api, fmtDate, fmtDateTime, fmtRange, num, type TermReport } from '../api'
import { tq, useSlug } from '../hooks'
import { Button, ErrorBox, Loading } from '../ui'
import { ProgressBadge, TopicIcon } from '../teaching'

/**
 * Printable term report for one student in one class. Shown the same way to the teacher, the owner and the parent:
 * it only holds released scores and check-ins the teacher chose to share. Use Print (or Save as PDF).
 */
export default function Report() {
  const slug = useSlug()
  const nav = useNavigate()
  const { seriesId, studentId } = useParams() as { seriesId: string; studentId: string }
  const q = useQuery({ queryKey: tq(slug, 'report', seriesId, studentId), queryFn: () => api<TermReport>(`/centre/${slug}/classes/${seriesId}/students/${studentId}/report`) })
  if (q.isLoading) return <Loading />
  if (q.error) return <ErrorBox error={q.error} />
  const r = q.data!

  return (
    <div className="mx-auto max-w-3xl space-y-4">
      <div className="flex items-center justify-between print:hidden">
        <Button variant="ghost" size="sm" className="-ml-2" onClick={() => nav(-1)}><ArrowLeft />Back</Button>
        <Button size="sm" onClick={() => window.print()}><Printer />Print or save as PDF</Button>
      </div>

      <article className="space-y-6 rounded-2xl border bg-card p-6 shadow-card sm:p-8 print:rounded-none print:border-0 print:p-0 print:shadow-none">
        <header className="border-b pb-4">
          <p className="text-xs font-semibold uppercase tracking-wider text-muted-foreground">{r.centreName} · Term report</p>
          <h1 className="mt-1 text-3xl font-bold tracking-tight">{r.studentName}</h1>
          <p className="mt-1 text-sm text-muted-foreground">
            {r.classTitle} ({r.subject}){r.yearLevel && ` · ${r.yearLevel}`}<br />
            Teacher: {r.teacherName} · {fmtRange(r.startDate, r.endDate)} · {r.sessionsHeld} of {r.sessionsTotal} lessons held
          </p>
        </header>

        <section className="grid grid-cols-2 gap-3 break-inside-avoid">
          <Stat label="Attendance" value={r.attendance.ratePercent === null ? 'Not marked yet' : `${r.attendance.ratePercent}%`}
            sub={r.attendance.ratePercent === null ? undefined : `${r.attendance.present} present · ${r.attendance.late} late · ${r.attendance.absent} absent`} />
          <Stat label="Homework handed in" value={r.homework.ratePercent === null ? 'Not marked yet' : `${r.homework.ratePercent}%`}
            sub={r.homework.ratePercent === null ? undefined : `${r.homework.done} on time · ${r.homework.late} late · ${r.homework.missing} missing`} />
        </section>

        <section className="break-inside-avoid">
          <h2 className="mb-2 text-lg font-bold tracking-tight">Test results</h2>
          {r.results.length === 0 ? <p className="text-sm text-muted-foreground">No results have been shared yet.</p> : (
            <table className="w-full text-sm">
              <thead>
                <tr className="border-b text-left text-xs text-muted-foreground">
                  <th className="py-2 font-medium">Test</th><th className="py-2 font-medium">Date</th>
                  <th className="py-2 text-right font-medium">Score</th><th className="py-2 text-right font-medium">%</th>
                </tr>
              </thead>
              <tbody>
                {r.results.map((x, i) => (
                  <tr key={i} className="border-b last:border-0">
                    <td className="py-2 font-medium">{x.title}</td>
                    <td className="py-2 text-muted-foreground">{fmtDate(x.date)}</td>
                    <td className="tabular whitespace-nowrap py-2 pl-3 text-right">{num(x.score)} / {num(x.maxScore)}</td>
                    <td className="tabular whitespace-nowrap py-2 pl-3 text-right font-semibold">{x.percent === null ? '' : `${num(x.percent)}%`}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </section>

        {r.curriculum && (
          <section>
            <h2 className="mb-1 text-lg font-bold tracking-tight">What we have covered</h2>
            <p className="mb-2 text-sm text-muted-foreground">{r.curriculum.title}: {r.curriculum.covered} of {r.curriculum.total} topics covered{r.curriculum.partial > 0 && `, ${r.curriculum.partial} in progress`}</p>
            <ul className="grid gap-x-6 sm:grid-cols-2">
              {r.curriculum.topics.map((t, i) => (
                <li key={i} className="flex items-start gap-2 py-1 text-sm break-inside-avoid"><TopicIcon status={t.status} className="mt-0.5 size-4" />{t.title}</li>
              ))}
            </ul>
          </section>
        )}

        <section>
          <h2 className="mb-2 text-lg font-bold tracking-tight">Teacher's comments</h2>
          {r.checkIns.length === 0 ? <p className="text-sm text-muted-foreground">No comments have been shared yet.</p> : (
            <ul className="space-y-3">
              {r.checkIns.map(c => (
                <li key={c.id} className="break-inside-avoid rounded-xl bg-muted/50 p-3 text-sm print:border">
                  <p className="flex flex-wrap items-center gap-2"><ProgressBadge flag={c.flag} /><span className="text-xs text-muted-foreground">{c.authorName ?? r.teacherName} · {fmtDateTime(c.createdAt)}</span></p>
                  {c.comment && <p className="mt-1.5 whitespace-pre-wrap leading-relaxed">{c.comment}</p>}
                </li>
              ))}
            </ul>
          )}
        </section>

        <p className="border-t pt-3 text-xs text-muted-foreground">Prepared {fmtDateTime(r.generatedAt)}. Scores and comments appear here once the teacher has shared them.</p>
      </article>
    </div>
  )
}

function Stat({ label, value, sub }: { label: string; value: string; sub?: string }) {
  const empty = !sub   // "Not marked yet": quieter than a real figure
  return (
    <div className="rounded-xl border p-4">
      <p className="text-xs font-semibold uppercase tracking-wider text-muted-foreground">{label}</p>
      <p className={empty ? 'mt-1 text-sm font-medium text-muted-foreground' : 'tabular mt-1 text-2xl font-bold'}>{value}</p>
      {sub && <p className="text-xs text-muted-foreground">{sub}</p>}
    </div>
  )
}

#include <stdint.h>
#include <windows.h>

typedef struct Sample {
    void *last;
    unsigned calls;
} Sample;
typedef void *(*Tail)(Sample *, void *);
extern void *controlled_tail(Sample *, void *);
static Tail volatile invoke = controlled_tail;

/* Same entry assembly as the native fixture, but a minimal independent body. */
__declspec(noinline) void *controlled_body(Sample *s, void *payload)
{
    ++s->calls;
    s->last = payload;
    return payload ? s : NULL;
}
void *controlled_target(void) { return (void *)controlled_tail; }
void *controlled_invoke(Sample *s, void *p) { return invoke(s, p); }

typedef struct Worker {
    Sample *sample;
    void *payload;
    void *result;
    DWORD tid;
} Worker;
static DWORD WINAPI worker_main(void *arg)
{
    Worker *w = (Worker *)arg;
    w->tid = GetCurrentThreadId();
    w->result = invoke(w->sample, w->payload);
    return 0;
}
int controlled_worker(Sample *s, void *p, void **result, DWORD *tid)
{
    Worker w = {s, p, NULL, 0};
    HANDLE h = CreateThread(NULL, 0, worker_main, &w, 0, NULL);
    if (!h) return 0;
    /* The stack context must survive the worker; process CI timeout handles hangs. */
    if (WaitForSingleObject(h, INFINITE) != WAIT_OBJECT_0) {
        CloseHandle(h);
        ExitProcess(2);
    }
    CloseHandle(h);
    *result = w.result;
    *tid = w.tid;
    return 1;
}

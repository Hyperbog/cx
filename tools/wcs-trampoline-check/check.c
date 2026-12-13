#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "funchook.h"

typedef struct Wrapper {
    struct Wrapper *prev, *next;
    void *payload;
} Wrapper;

typedef struct Queue {
    Wrapper *head, *tail;
    unsigned count;
    unsigned body_calls;
    Wrapper storage[4];
} Queue;

typedef Wrapper *(*Tail)(Queue *, void *);
extern Wrapper *controlled_tail(Queue *, void *);
static Tail original;
static Tail volatile invoke = controlled_tail;
static unsigned hook_calls, assertions;
static Queue *seen_queue;
static void *seen_payload;

static void expect(int ok, const char *what)
{
    ++assertions;
    if (!ok) {
        fprintf(stderr, "EFP_TRAMPOLINE_FAIL: %s\n", what);
        exit(1);
    }
}

static void check_rc(funchook_t *fh, int rc, const char *what)
{
    if (rc != 0)
        fprintf(stderr, "%s: rc=%d %s\n", what, rc, funchook_error_message(fh));
    expect(rc == 0, what);
}

/* Deliberately independent from the game's allocator and object layout. */
__declspec(noinline) Wrapper *controlled_body(Queue *q, void *payload)
{
    ++q->body_calls;
    if (!payload || q->count >= 4) return NULL;
    Wrapper *w = &q->storage[q->count++];
    w->payload = payload;
    w->prev = q->tail;
    w->next = NULL;
    if (q->tail) q->tail->next = w;
    else q->head = w;
    q->tail = w;
    return w;
}

static __declspec(noinline) Wrapper *observer(Queue *q, void *payload)
{
    ++hook_calls;
    seen_queue = q;
    seen_payload = payload;
    return original(q, payload);
}

int main(void)
{
    const unsigned char expected[] = {0x48,0x89,0x5c,0x24,0x10,0x57,0x48,0x83,0xec,0x20};
    unsigned char before[sizeof expected];
    Queue a = {0}, b = {0}, direct = {0};
    uint64_t p = UINT64_C(0x1122334455667788), q = UINT64_C(0xfedcba9876543210);
    void *target = (void *)controlled_tail;
    expect(sizeof(void *) == 8, "Windows x64 pointer width");
    memcpy(before, target, sizeof before);
    expect(memcmp(before, expected, sizeof expected) == 0, "exact synthetic entry bytes");
    expect(invoke(&a, &p) == &a.storage[0] && a.body_calls == 1 &&
        a.count == 1 && hook_calls == 0, "unhooked baseline");
    funchook_t *fh = funchook_create();
    expect(fh != NULL, "create");
    void *tramp = target;
    check_rc(fh, funchook_prepare(fh, &tramp, (void *)observer), "prepare");
    expect(tramp && tramp != target, "separate trampoline");
    expect(memcmp(before, target, sizeof before) == 0, "prepare does not install");
    original = (Tail)tramp;
    check_rc(fh, funchook_install(fh, 0), "install");
    expect(memcmp(before, target, sizeof before) != 0, "entry patched");
    expect(invoke(&a, &q) == &a.storage[1], "exact returned wrapper");
    expect(seen_queue == &a && seen_payload == &q && hook_calls == 1 &&
        a.body_calls == 2 && a.count == 2, "arguments and exactly one original call");
    expect(a.head == &a.storage[0] && a.tail == &a.storage[1] &&
        a.head->next == a.tail && a.tail->prev == a.head &&
        a.tail->payload == &q && a.tail->next == NULL, "native body side effects");
    expect(invoke(&b, &p) == &b.storage[0] && seen_queue == &b &&
        seen_payload == &p && b.body_calls == 1 && hook_calls == 2, "second owner");
    expect(invoke(&b, NULL) == NULL && b.count == 1 &&
        b.body_calls == 2 && hook_calls == 3 && seen_payload == NULL, "null return forwarded");
    expect(original(&direct, &q) == &direct.storage[0] &&
        direct.body_calls == 1 && hook_calls == 3, "trampoline bypasses observer");
    check_rc(fh, funchook_uninstall(fh, 0), "uninstall");
    expect(memcmp(before, target, sizeof before) == 0, "entry restored");
    expect(invoke(&b, &q) == &b.storage[1] && b.body_calls == 3 &&
        hook_calls == 3 && b.count == 2, "unhooked forwarding restored");
    expect(funchook_destroy(fh) == 0, "destroy");
    printf("EFP_CONTROLLED_TRAMPOLINE_PASS (%u assertions, synthetic x64 entry, patched static funchook, no game authority)\n", assertions);
    return 0;
}

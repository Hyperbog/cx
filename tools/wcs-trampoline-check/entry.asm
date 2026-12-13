; Synthetic Windows x64 entry, not game code. Reproduce only the
; audited AddTail prologue shape; call a controlled C implementation.
EXTERN controlled_body:PROC
PUBLIC controlled_tail
.code
controlled_tail PROC FRAME
    mov QWORD PTR [rsp+10h], rbx
    push rdi
    .pushreg rdi
    sub rsp, 20h
    .allocstack 20h
    .endprolog
    mov rdi, rcx
    call controlled_body
    add rsp, 20h
    pop rdi
    ret
controlled_tail ENDP
END

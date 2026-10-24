" Vim indent file
" Language:    Topsy Turvy

if exists('b:did_indent')
  finish
endif

let b:did_indent = 1

setlocal indentexpr=TopsyTurvyIndent(v:lnum)
setlocal indentkeys=o,O,0=THE\ CURTAIN,0=MY\ DUTY\ IS\ DISCHARGED.,0=THE\ TERM\ EXPIRES.,0=THAT\ CONCLUDES,0=SO\ MUCH\ FOR\ THAT.,0=NOTHING\ COULD,0=UNDER\ ORDERS.,0=OR\\,\ IF\ NOT\\,,0=OTHERWISE\\,,0=WHEN\ ACTING\ AS,0=FAILING\ ALL,0=WITH\ GRATITUDE,0=MODIFIED\ RAPTURE
let b:undo_indent = 'setlocal indentexpr< indentkeys<'

if exists('*TopsyTurvyIndent')
  finish
endif

" Each list holds the phrases that begin a line of that depth class.
let s:post_increase_1 = ['PRINCIPALS', 'IT IS MY DUTY TO PERFORM', 'BY A LEGAL FICTION',
      \ 'SHOULD IT TRANSPIRE THAT', 'WITH THE GREATEST RESPECT,', 'QUITE SO.']
let s:post_increase_2 = ['IN WHICH CAPACITY?', 'YEOMAN']
let s:pre_decrease_1 = ['THE CURTAIN RISES.', 'MY DUTY IS DISCHARGED.', 'THE TERM EXPIRES.',
      \ 'THAT CONCLUDES THE MATTER.']
let s:pre_decrease_2 = ['SO MUCH FOR THAT.', 'NOTHING COULD BE MORE SATISFACTORY.', 'UNDER ORDERS.']
let s:mid_block = ['OR, IF NOT,', 'OTHERWISE,', 'WHEN ACTING AS', 'FAILING ALL OF THE ABOVE,',
      \ 'WITH GRATITUDE', 'MODIFIED RAPTURE']

" Tests whether a line begins with a keyword phrase.
"
" Ignores case and treats runs of whitespace as one space.
"
" Args:
"   line: The source line to test.
"   phrase: A keyword phrase from the depth lists above.
"
" Returns:
"   1 on a match, otherwise 0.
function! s:StartsWith(line, phrase) abort
  let l:normalised_line = substitute(tolower(a:line), '^\s*', '', '')
  let l:normalised_line = substitute(l:normalised_line, '\s\+', ' ', 'g')
  let l:phrase = tolower(a:phrase)
  if l:normalised_line[: len(l:phrase) - 1] !=# l:phrase
    return 0
  endif

  " Keywords without trailing punctuation must end at a word boundary.
  return l:phrase =~# '[.,?]$' || l:normalised_line[len(l:phrase)] !~# '[A-Za-z0-9_-]'
endfunction

" Tests whether a line begins with any phrase in a list.
"
" Args:
"   line: The source line to test.
"   phrases: A list of keyword phrases.
"
" Returns:
"   1 if any phrase matches, otherwise 0.
function! s:AnyStartsWith(line, phrases) abort
  for l:phrase in a:phrases
    if s:StartsWith(a:line, l:phrase)
      return 1
    endif
  endfor

  return 0
endfunction

" Works out how many levels of depth a line adds after it is written.
"
" Args:
"   line: The source line.
"
" Returns:
"   0, 1 or 2.
function! s:Increase(line) abort
  if s:AnyStartsWith(a:line, s:post_increase_2)
    return 2
  endif

  if s:AnyStartsWith(a:line, s:post_increase_1) || s:AnyStartsWith(a:line, s:mid_block)
    return 1
  endif

  return 0
endfunction

" Works out how many levels of depth a line removes before it is written.
"
" Args:
"   line: The source line.
"
" Returns:
"   0, 1 or 2.
function! s:Decrease(line) abort
  if s:AnyStartsWith(a:line, s:pre_decrease_2)
    return 2
  endif

  if s:AnyStartsWith(a:line, s:pre_decrease_1) || s:AnyStartsWith(a:line, s:mid_block)
    return 1
  endif

  return 0
endfunction

" Tests whether a line is the optional `or,` subtitle line.
"
" Args:
"   line: The source line.
"
" Returns:
"   1 for a subtitle line, 0 for anything else, including `OR, IF NOT,`.
function! s:IsSubtitle(line) abort
  return a:line =~? '^\s*or,' && a:line !~? '^\s*or,\s\+if\s\+not,'
endfunction

" Tests whether the first non-blank character of a line is inside a comment.
"
" Args:
"   line_number: The line number.
"
" Returns:
"   1 if it is a comment, otherwise 0.
function! s:IsComment(line_number) abort
  let l:column = match(getline(a:line_number), '\S') + 1
  if l:column < 1
    return 0
  endif

  for l:group_id in synstack(a:line_number, l:column)
    if synIDattr(l:group_id, 'name') =~# 'Comment$'
      return 1
    endif
  endfor

  return 0
endfunction

" Calculates the indent for a line, matching the Language Server's formatter.
"
" Used as the value of indentexpr.
"
" Args:
"   line_number: The line number to indent.
"
" Returns:
"   The indent in columns, or -1 to leave the line as typed.
function! TopsyTurvyIndent(line_number) abort
  let l:line = getline(a:line_number)

  " The optional subtitle line `or,` is always indented two spaces.
  if s:IsSubtitle(l:line)
    return 2
  endif

  " Leave comment bodies exactly as typed.
  if s:IsComment(a:line_number) && l:line =~# '\S'
    return -1
  endif

  let l:previous_line_number = prevnonblank(a:line_number - 1)
  while l:previous_line_number > 0
        \ && (s:IsComment(l:previous_line_number) || s:IsSubtitle(getline(l:previous_line_number)))
    let l:previous_line_number = prevnonblank(l:previous_line_number - 1)
  endwhile

  if l:previous_line_number == 0
    return 0
  endif

  let l:indent = indent(l:previous_line_number) + s:Increase(getline(l:previous_line_number)) * shiftwidth()
  let l:indent -= s:Decrease(l:line) * shiftwidth()
  return max([l:indent, 0])
endfunction

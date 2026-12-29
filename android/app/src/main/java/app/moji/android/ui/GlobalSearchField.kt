package app.moji.android.ui

import androidx.activity.compose.BackHandler
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.input.key.*
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.TextRange
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.TextFieldValue
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import app.moji.android.*
import app.moji.android.data.*
import kotlinx.coroutines.*

private data class SearchHit(
    val book: Notebook, val noteId: String?, val title: String, val detail: String, val archived: Boolean
)

// A new edit replaces the entire request, including any pending Enter. Closing
// the popup drops it, even before Compose cancels the previous coroutine.
private class SearchRequest(val query: String) {
    var hits by mutableStateOf<List<SearchHit>?>(null)
    var selected by mutableIntStateOf(0)
    var submitWhenReady = false
}

private suspend fun searchWorkspace(workspace: Workspace, query: String): List<SearchHit> = withContext(Dispatchers.Default) {
    fun rank(text: String) = when {
        query.isEmpty() || text.equals(query, ignoreCase = true) -> 0
        text.startsWith(query, ignoreCase = true) -> 1
        text.contains(query, ignoreCase = true) -> 2
        else -> 3
    }
    data class Candidate(val rank: Int, val book: Notebook, val note: Note?)
    val books = workspace.liveBooks.associateBy { it.id }
    val matches = mutableListOf<Candidate>()
    if (query.isNotEmpty()) for (book in books.values) {
        ensureActive()
        val score = rank(book.name)
        if (score < 3) matches.add(Candidate(score, book, null))
    }
    for (note in workspace.notes) {
        ensureActive()
        if (note.deletedAt != null || note.purgedAt != null) continue
        val book = books[note.notebookId] ?: continue
        var score = rank(note.title)
        if (score == 3 && !Records.matches(note, query, book.mode)) {
            if (rank(book.name) == 3) continue
            score = 4
        }
        matches.add(Candidate(score, book, note))
    }
    matches.sortWith(compareBy<Candidate> { it.rank }.thenByDescending { it.note?.updatedAt ?: Long.MAX_VALUE })
    // Never retain note contents, password fields or snippets in the menu state.
    matches.take(if (query.isEmpty()) 8 else 80).map { (_, book, note) ->
        if (note == null) SearchHit(book, null, book.name, "记事本 · ${book.mode.label}", false)
        else SearchHit(book, note.id, note.title.ifBlank { "未命名记录" },
            book.name + " · " + Records.relative(note.updatedAt) + if (note.archived) " · 归档" else "", note.archived)
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable fun GlobalSearchField(s: AppState, vm: MojiViewModel, request: Int, active: Boolean, chosen: () -> Unit, visible: (Boolean) -> Unit) {
    val workspace = s.workspace ?: return
    val epoch = vm.workspaceEpoch
    var input by remember(epoch) { mutableStateOf(TextFieldValue("")) }
    var pending by remember(epoch) { mutableStateOf<SearchRequest?>(null) }
    var consumed by remember { mutableIntStateOf(0) }
    val focus = remember { FocusRequester() }
    val focusManager = LocalFocusManager.current
    val keyboard = LocalSoftwareKeyboardController.current
    val menuScroll = rememberScrollState()
    val density = LocalDensity.current
    val visibility by rememberUpdatedState(visible)
    val current = pending?.takeIf { active }
    val results = current?.hits.orEmpty()

    fun edit(value: TextFieldValue) {
        if (active && value.text != input.text) pending = SearchRequest(value.text.trim())
        input = value
    }
    fun dismiss() {
        pending = null
        focusManager.clearFocus()
        keyboard?.hide()
    }
    fun open(search: SearchRequest, hit: SearchHit) {
        if (!active || pending !== search || vm.workspaceEpoch != epoch) return
        val live = vm.state.value.workspace ?: return
        if (live.liveBooks.none { it.id == hit.book.id }) return
        if (hit.noteId != null && live.notes.none {
            it.id == hit.noteId && it.notebookId == hit.book.id && it.deletedAt == null && it.purgedAt == null && it.archived == hit.archived
        }) return
        dismiss()
        input = TextFieldValue("")
        vm.navigate(if (hit.archived) "archive" else hit.book.id)
        if (hit.noteId != null) vm.select(hit.noteId) else vm.focusRecords()
        chosen()
    }
    fun submit() {
        val search = pending ?: return
        val hits = search.hits
        if (hits == null) search.submitWhenReady = true
        else hits.getOrNull(search.selected)?.let { open(search, it) }
    }

    if (current != null) {
        LaunchedEffect(current, workspace.notes, workspace.notebooks) {
            current.hits = null
            current.selected = 0
            if (current.query.isNotEmpty()) delay(100)
            val hits = searchWorkspace(workspace, current.query)
            if (pending !== current || vm.workspaceEpoch != epoch) return@LaunchedEffect
            current.hits = hits
            if (current.submitWhenReady) {
                current.submitWhenReady = false
                hits.firstOrNull()?.let { open(current, it) }
            }
        }
        LaunchedEffect(current, current.selected, results, menuScroll.viewportSize) {
            if (menuScroll.viewportSize <= 0) return@LaunchedEffect
            val row = with(density) { 64.dp.toPx() }
            val top = with(density) { 8.dp.toPx() } + current.selected * row
            val bottom = top + row
            when {
                current.selected == 0 -> menuScroll.scrollTo(0)
                top < menuScroll.value -> menuScroll.animateScrollTo(top.toInt())
                bottom > menuScroll.value + menuScroll.viewportSize -> menuScroll.animateScrollTo((bottom - menuScroll.viewportSize).toInt())
            }
        }
    }
    LaunchedEffect(request, active) {
        if (!active) pending = null
        else if (request > consumed) {
            consumed = request
            input = input.copy(selection = TextRange(0, input.text.length))
            focus.requestFocus()
            pending = SearchRequest(input.text.trim())
            keyboard?.show()
        }
    }
    SideEffect { visibility(current != null) }
    DisposableEffect(Unit) { onDispose { visibility(false) } }
    BackHandler(enabled = current != null) { dismiss() }
    ExposedDropdownMenuBox(
        expanded = current != null,
        onExpandedChange = { pending = if (it && active) SearchRequest(input.text.trim()) else null },
        modifier = Modifier.fillMaxWidth()
    ) {
        OutlinedTextField(
            input, ::edit, colors = searchColors(),
            modifier = Modifier.fillMaxWidth().testTag("global-search").focusRequester(focus)
                .onFocusChanged { if (!it.isFocused) pending = null }
                .onPreviewKeyEvent { event ->
                    if (event.type != KeyEventType.KeyDown || !active) false else when (event.key) {
                        Key.DirectionDown, Key.DirectionUp -> {
                            if (current == null) pending = SearchRequest(input.text.trim())
                            else {
                                val step = if (event.key == Key.DirectionDown) 1 else -1
                                current.selected = (current.selected + step).coerceIn(0, results.lastIndex.coerceAtLeast(0))
                            }
                            true
                        }
                        Key.Enter -> {
                            if (pending == null) pending = SearchRequest(input.text.trim())
                            else submit()
                            true
                        }
                        Key.Escape -> { dismiss(); true }
                        Key.Tab -> { pending = null; false }
                        else -> false
                    }
                }.menuAnchor(MenuAnchorType.PrimaryEditable),
            singleLine = true, textStyle = MaterialTheme.typography.bodyMedium, shape = RoundedCornerShape(12.dp),
            placeholder = { Text("搜索", style = MaterialTheme.typography.bodyMedium) },
            leadingIcon = { Icon(MojiIcons.Search, null, Modifier.size(20.dp)) },
            trailingIcon = if (input.text.isNotEmpty()) ({
                IconButton(onClick = { focus.requestFocus(); edit(TextFieldValue("")) }) {
                    Icon(MojiIcons.Close, "清除搜索", Modifier.size(18.dp))
                }
            }) else null,
            keyboardOptions = KeyboardOptions(imeAction = ImeAction.Search),
            keyboardActions = KeyboardActions(onSearch = { submit() })
        )
        ExposedDropdownMenu(
            expanded = current != null, onDismissRequest = { pending = null },
            matchTextFieldWidth = false, scrollState = menuScroll,
            modifier = Modifier.widthIn(min = 220.dp, max = 340.dp).heightIn(max = 340.dp).testTag("global-search-results")
        ) {
            if (current == null) return@ExposedDropdownMenu
            if (current.hits == null) {
                Box(Modifier.width(250.dp).height(48.dp), contentAlignment = Alignment.Center) {
                    CircularProgressIndicator(Modifier.size(16.dp), strokeWidth = 2.dp)
                }
            }
            val colors = LocalMojiPalette.current.colors
            results.forEachIndexed { index, hit ->
                val marked = index == current.selected
                val ink = if (marked) color(colors.getValue("RecordSelectedInk")) else MaterialTheme.colorScheme.onSurface
                val sub = if (marked) color(colors.getValue("RecordSelectedSub")) else MaterialTheme.colorScheme.onSurfaceVariant
                DropdownMenuItem(
                    onClick = { open(current, hit) },
                    modifier = Modifier.height(64.dp).background(if (marked) color(colors.getValue("RecordSelected")) else Color.Transparent, RoundedCornerShape(8.dp))
                        .testTag(if (hit.noteId == null) "global-book-${hit.book.id}" else "global-result-${hit.noteId}"),
                    text = {
                        Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                            Text(hit.title, maxLines = 1, overflow = TextOverflow.Ellipsis, color = ink, style = MaterialTheme.typography.bodyMedium)
                            Text(hit.detail, style = MaterialTheme.typography.labelSmall, maxLines = 1, overflow = TextOverflow.Ellipsis, color = sub)
                        }
                    },
                    leadingIcon = { Icon(if (hit.noteId == null) notebookIcon(hit.book) else modeIcon(hit.book.mode), null, Modifier.size(20.dp), tint = if (marked) ink else sub) }
                )
            }
            if (results.isEmpty() && current.hits != null) {
                DropdownMenuItem(text = { Text(if (current.query.isEmpty()) "暂无记录" else "没有找到记录") }, onClick = {}, enabled = false)
            }
        }
    }
}

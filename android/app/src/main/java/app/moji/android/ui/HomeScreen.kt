package app.moji.android.ui

import androidx.activity.compose.BackHandler
import androidx.compose.animation.animateColorAsState
import androidx.compose.animation.core.*
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.foundation.focusable
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.grid.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import sh.calvin.reorderable.*
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import app.moji.android.*
import app.moji.android.data.*

@Composable internal fun rememberNotebookCounts(workspace: Workspace): Map<String, Int> =
    remember(workspace.notes) {
        workspace.notes.asSequence()
            .filter { it.deletedAt == null && it.purgedAt == null && !it.archived }
            .groupingBy { it.notebookId }.eachCount()
    }

@OptIn(androidx.compose.foundation.ExperimentalFoundationApi::class)
@Composable fun HomeScreen(vm: MojiViewModel, s: AppState, newBook: () -> Unit, editBook: (Notebook) -> Unit) {
    val w = s.workspace ?: return
    val gridState=rememberLazyGridState();val haptic=LocalHapticFeedback.current
    val (preview,dragInteractions)=rememberNotebookReorderPreview(w.id,w.liveBooks.map{it.id},vm::setBookOrder)
    val booksById = remember(w.notebooks) { w.liveBooks.associateBy { it.id } }
    val counts = rememberNotebookCounts(w)
    val recent = remember(w.notes, booksById) {
        w.notes.asSequence().filter {
            it.deletedAt == null && it.purgedAt == null && !it.archived && it.notebookId in booksById
        }.sortedByDescending { it.updatedAt }.take(6).toList()
    }
    val reordering=rememberReorderableLazyGridState(gridState){from,to->preview.move(from.key.toString(),to.key.toString())}
    BoxWithConstraints(Modifier.fillMaxSize()) {
        val compact = maxWidth < 600.dp
        val padding = if (compact) 16.dp else 32.dp
        LazyVerticalGrid(state=gridState,modifier = Modifier.widthIn(max = 1120.dp).fillMaxWidth().align(Alignment.TopCenter), columns = if(compact)GridCells.Fixed(2) else GridCells.Adaptive(180.dp), contentPadding = PaddingValues(horizontal = padding, vertical = 10.dp), horizontalArrangement = Arrangement.spacedBy(16.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            if (booksById.isEmpty()) item(span = { GridItemSpan(maxLineSpan) }) {
                Text("点下方的加号，创建第一个记事本。", Modifier.testTag("empty-notebooks"), style = MaterialTheme.typography.bodyMedium,
                    color = MaterialTheme.colorScheme.onSurfaceVariant)
            }
            items(preview.order.mapNotNull{booksById[it]}, key = { it.id }) { book -> ReorderableItem(reordering,key=book.id,animateItemModifier=Modifier.animateItem(fadeInSpec=null,placementSpec=tween(150),fadeOutSpec=null)){dragging->
                NotebookCard(book,counts[book.id] ?: 0,{vm.navigate(book.id)},{editBook(book)},Modifier.longPressDraggableHandle(interactionSource=dragInteractions,onDragStarted={preview.begin();haptic.performHapticFeedback(HapticFeedbackType.LongPress)}))
            } }
            item(key="add-notebook"){AddNotebookCard(newBook)}
            if (recent.isNotEmpty()) item(span = { GridItemSpan(maxLineSpan) }) {
                Row(Modifier.fillMaxWidth().padding(top = 12.dp), verticalAlignment = Alignment.CenterVertically) {
                    Text("最近记录", style = MaterialTheme.typography.titleMedium, modifier = Modifier.weight(1f))
                    TextButton(onClick = { vm.navigate("all") }) { Text("查看全部"); Icon(MojiIcons.ChevronRight, null, Modifier.size(16.dp)) }
                }
            }
            items(recent, key = { "recent-${it.id}" }, span = { GridItemSpan(maxLineSpan) }) { note ->
                val book = booksById.getValue(note.notebookId)
                Surface(onClick = { vm.navigate(book.id); vm.select(note.id) }, color = frost(raised = true), shape = RoundedCornerShape(14.dp)) { Row(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 12.dp), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                    Icon(notebookIcon(book), null, Modifier.size(20.dp), tint = MaterialTheme.colorScheme.onSurfaceVariant)
                    Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(4.dp)) { Text(note.title.ifBlank { "未命名记录" },fontWeight = FontWeight.Medium, maxLines = 1, overflow = TextOverflow.Ellipsis, style = MaterialTheme.typography.bodyLarge); Text(book.name, style = MaterialTheme.typography.labelSmall, color = MaterialTheme.colorScheme.onSurfaceVariant) }
                    if (note.favorite) Icon(MojiIcons.Star, null, Modifier.size(15.dp), tint = MaterialTheme.colorScheme.secondary)
                    Text(Records.relative(note.updatedAt), style = MaterialTheme.typography.labelSmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
                } }
            }

        }
    }
}

@OptIn(androidx.compose.foundation.ExperimentalFoundationApi::class)
@Composable fun NoteList(vm: MojiViewModel, s: AppState, modifier: Modifier = Modifier,
    editBook: (Notebook) -> Unit, overview: Boolean = false, openNavigation: (() -> Unit)? = null,
    detailActions: @Composable RowScope.() -> Unit = {}) {
    val w = s.workspace ?: return; val notes = vm.filtered()
    val recordListFocus=remember{FocusRequester()}
    var selected by remember(s.view,s.selectedId) { RecordCommandState(emptySet<String>()){vm.recordSelection=it} }; var selecting by remember(s.view,s.selectedId){RecordCommandState(false){vm.recordSelectionMode=it}}; var sortMenu by remember { mutableStateOf(false) }; var purge by remember { mutableStateOf(false) }
    val selectedIndex=notes.indexOfFirst{it.id==s.selectedId}.coerceAtLeast(0)
    // Overview scroll is saved per notebook. Detail starts at the opened record,
    // never at a previous record's saved offset or at the top of a long list.
    val recordGridState=if(overview)rememberLazyGridState()else remember(s.view){LazyGridState(firstVisibleItemIndex=selectedIndex)}
    LaunchedEffect(s.selectedId,overview){if(!overview&&s.selectedId!=null){val at=notes.indexOfFirst{it.id==s.selectedId};if(at>=0&&recordGridState.layoutInfo.visibleItemsInfo.none{it.key==s.selectedId})recordGridState.scrollToItem(at)}}
    BackHandler(selecting){selected=emptySet();selecting=false}
    val visibleIds=notes.map{it.id}.toSet();LaunchedEffect(visibleIds){selected=selected.intersect(visibleIds)}
    Box(modifier.fillMaxHeight().focusRequester(recordListFocus).focusable()) {
    if (!overview) Box(Modifier.matchParentSize().background(MaterialTheme.colorScheme.background))
    Column(Modifier.fillMaxSize()) {
        Column(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 12.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            val canPaste = s.recordClipboardReady && vm.hasRecordClipboard() && w.liveBooks.any { it.id == s.view }
            if (!overview) Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                if (openNavigation != null) Tool(MojiIcons.Menu, "打开导航", action = openNavigation)
                TextButton(
                    onClick = vm::clearSelection, modifier = Modifier.weight(1f).testTag("back-to-overview"),
                    contentPadding = PaddingValues(0.dp)
                ) {
                    Icon(MojiIcons.ArrowBack, "返回卡片网格", Modifier.size(17.dp))
                    Spacer(Modifier.width(6.dp))
                    Text(viewTitle(s), Modifier.weight(1f), maxLines = 1, overflow = TextOverflow.Ellipsis,
                        style = MaterialTheme.typography.bodyLarge, color = MaterialTheme.colorScheme.onSurface)
                }
                detailActions()
            }
            OutlinedTextField(s.search, vm::search, Modifier.fillMaxWidth().onFocusChanged{if(it.hasFocus)vm.recordKeyboardScope=false}.testTag("list-search"), placeholder = { Text("搜索记录…", style = MaterialTheme.typography.bodyMedium) }, leadingIcon = { Icon(MojiIcons.Search, null, Modifier.size(18.dp)) }, trailingIcon = if (s.search.isNotBlank()) ({ Tool(MojiIcons.Close, "清除搜索") { vm.search("") } }) else null, singleLine = true, shape = RoundedCornerShape(12.dp), colors = searchColors())
            Row(verticalAlignment = Alignment.CenterVertically) {
                Box { TextButton(onClick = { sortMenu = true }, contentPadding = PaddingValues(0.dp)) { Text(when (s.sort) { "name" -> "名称顺序"; "created" -> "创建时间"; else -> "最近编辑" }, style = MaterialTheme.typography.labelSmall); Icon(MojiIcons.ExpandMore, null, Modifier.size(16.dp)) }; DropdownMenu(sortMenu, { sortMenu = false }) { listOf("updated" to "最近编辑", "created" to "创建时间", "name" to "名称顺序").forEach { (id, title) -> DropdownMenuItem(text = { Text(title) }, onClick = { vm.sort(id); sortMenu = false }) } } }
                Spacer(Modifier.weight(1f))
                if (canPaste) TextButton(onClick = { vm.pasteRecords() }, modifier = Modifier.testTag("paste-records")) { Text("粘贴") }
                if(!selecting)TextButton(onClick={recordListFocus.requestFocus();vm.recordKeyboardScope=true;selecting=true;selected=emptySet()},modifier=Modifier.testTag("select-records")){Text("选择")}
                if (s.view == "trash") TextButton(onClick = { selected = w.notes.filter { it.deletedAt != null && it.purgedAt == null }.map { it.id }.toSet(); purge = true }, enabled = w.notes.any { it.deletedAt != null && it.purgedAt == null }, modifier = Modifier.testTag("empty-trash")) { Text("清空回收站") }
            }
        }
        if(selecting)Surface(color=MaterialTheme.colorScheme.primaryContainer){Column(Modifier.fillMaxWidth().padding(horizontal=12.dp)){
            Row(verticalAlignment=Alignment.CenterVertically){Text("已选 ${selected.size}",Modifier.weight(1f),style=MaterialTheme.typography.labelSmall)
                TextButton(onClick={recordListFocus.requestFocus();vm.recordKeyboardScope=true;selected=if(selected.size==notes.size)emptySet()else notes.map{it.id}.toSet()},modifier=Modifier.testTag("select-all-records")){Text(if(selected.isNotEmpty()&&selected.size==notes.size)"取消全选"else"全选")}
                TextButton(onClick={selected=emptySet();selecting=false},modifier=Modifier.testTag("cancel-record-selection")){Text("取消")}
            }
            Row(verticalAlignment=Alignment.CenterVertically){
                TextButton(onClick={vm.copyRecords(selected,false)},enabled=selected.isNotEmpty(),modifier=Modifier.testTag("copy-records")){Text("复制")}
                TextButton(onClick={vm.copyRecords(selected,true)},enabled=selected.isNotEmpty(),modifier=Modifier.testTag("cut-records")){Text("剪切")}
                Spacer(Modifier.weight(1f))
                TextButton(onClick={if(s.view=="trash")purge=true else{vm.trash(selected);selected=emptySet();selecting=false}},enabled=selected.isNotEmpty(),modifier=Modifier.testTag("delete-selected-records")){Text("删除",color=if(selected.isNotEmpty())MaterialTheme.colorScheme.error else MaterialTheme.colorScheme.onSurfaceVariant)}
            }
        }}
        LazyVerticalGrid(columns=if(overview)GridCells.Adaptive(240.dp)else GridCells.Fixed(1),state=recordGridState,modifier=Modifier.weight(1f).testTag("note-list"), contentPadding = PaddingValues(if (overview) 16.dp else 8.dp, 8.dp), horizontalArrangement=Arrangement.spacedBy(12.dp),verticalArrangement = Arrangement.spacedBy(if (overview) 12.dp else 3.dp)) {
            items(notes, key = { it.id },contentType={"record"}) { note -> var contextMenu by remember(note.id){mutableStateOf(false)}
                val clickCard:()->Unit={recordListFocus.requestFocus();vm.recordKeyboardScope=true;if(!selecting)vm.select(note.id)else selected=if(note.id in selected)selected-note.id else selected+note.id}
                val gestures=if(selecting&&note.id in selected)Modifier.recordDragSource(vm,selected,clickCard){note.id in selected}else Modifier.combinedClickable(onClick=clickCard,onLongClick={recordListFocus.requestFocus();vm.recordKeyboardScope=true;selecting=true;selected=selected+note.id})
                val mode = w.notebooks.first { it.id == note.notebookId }.mode;val chosen=if(selecting)note.id in selected else s.selectedId==note.id
                val preview=remember(note.content,note.variables,note.username,mode){if(mode==NoteMode.Password)note.username else Records.plain(PromptVariables.display(note)).take(100)}
                val batch = chosen && selecting
                val colors = LocalMojiPalette.current.colors
                // Keep batch actions high contrast from the first frame.
                val bg = when {
                    batch -> color(colors.getValue("RecordSelected"))
                    overview -> frost(raised = true)
                    else -> animateColorAsState(
                        if (chosen) MaterialTheme.colorScheme.primaryContainer else Color.Transparent,
                        animationSpec = tween(115), label = "record-selection"
                    ).value
                }
                val ink = when {
                    batch -> color(colors.getValue("RecordSelectedInk"))
                    chosen -> MaterialTheme.colorScheme.onPrimaryContainer
                    else -> MaterialTheme.colorScheme.onSurface
                }
                Surface(shape = RoundedCornerShape(if (overview) 17.dp else 12.dp), color = bg, contentColor = ink,
                    modifier = Modifier.fillMaxWidth().then(if(overview)Modifier.height(190.dp)else Modifier).testTag("record-card-${note.id}").recordContextTrigger{contextMenu=true;recordListFocus.requestFocus();vm.recordKeyboardScope=true}.then(gestures)) {
                    DropdownMenu(contextMenu,{contextMenu=false}){
                        val ids=if(selecting&&note.id in selected)selected else setOf(note.id)
                        DropdownMenuItem(text={Text("复制记录")},onClick={vm.copyRecords(ids,false);contextMenu=false})
                        DropdownMenuItem(text={Text("剪切记录")},onClick={vm.copyRecords(ids,true);contextMenu=false})
                        DropdownMenuItem(text={Text("粘贴记录")},enabled=s.recordClipboardReady&&w.liveBooks.any{it.id==s.view},onClick={vm.pasteRecords();contextMenu=false})
                        DropdownMenuItem(text={Text("创建副本")},enabled=ids.size==1,onClick={vm.duplicate(note);contextMenu=false})
                    }
                    Row(Modifier.padding(if (overview) 16.dp else 12.dp), verticalAlignment = Alignment.CenterVertically) {
                        if (selecting) Checkbox(note.id in selected, { vm.recordKeyboardScope=true;selected = if (note.id in selected) selected - note.id else selected + note.id }, Modifier.padding(end = 6.dp).testTag("select-record-${note.id}"),colors=CheckboxDefaults.colors(checkedColor=color(LocalMojiPalette.current.colors.getValue("RecordSelectedInk")),checkmarkColor=color(LocalMojiPalette.current.colors.getValue("RecordSelected"))))
                        Column(Modifier.weight(1f).then(if(overview)Modifier.fillMaxHeight()else Modifier), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                            Row(verticalAlignment = Alignment.CenterVertically) { Text(note.title.ifBlank { "未命名记录" }, Modifier.weight(1f), maxLines = 1, overflow = TextOverflow.Ellipsis, style = if (overview) MaterialTheme.typography.titleMedium else MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold); if (note.favorite) Icon(MojiIcons.Star, null, Modifier.size(13.dp), tint = MaterialTheme.colorScheme.secondary) }
                            Text(preview, style = MaterialTheme.typography.bodyMedium, color = if(batch)color(colors.getValue("RecordSelectedSub"))else MaterialTheme.colorScheme.onSurfaceVariant, maxLines = if (overview) 2 else 1, overflow = TextOverflow.Ellipsis)
                            if(overview)Spacer(Modifier.weight(1f));Row(Modifier.fillMaxWidth(),verticalAlignment=Alignment.CenterVertically){Text(Records.relative(note.updatedAt),Modifier.weight(1f),style=MaterialTheme.typography.labelSmall,color=if(batch)color(colors.getValue("RecordSelectedSub"))else MaterialTheme.colorScheme.onSurfaceVariant);if(!selecting){IconToggleButton(checked=note.pinned,onCheckedChange={vm.togglePin(note.id)},modifier=Modifier.size(34.dp).testTag("pin-record-${note.id}"),colors=IconButtonDefaults.iconToggleButtonColors(contentColor=if(chosen)ink else MaterialTheme.colorScheme.onSurfaceVariant,checkedContentColor=if(batch)bg else MaterialTheme.colorScheme.onPrimary,checkedContainerColor=if(batch)ink else MaterialTheme.colorScheme.primary)){Icon(if(note.pinned)MojiIcons.PushPinFilled else MojiIcons.PushPin,if(note.pinned)"取消置顶"else"置顶记录",Modifier.size(17.dp))}}}
                        }
                    }
                }
            }
            if (notes.isEmpty()) item(span = { GridItemSpan(maxLineSpan) }) {
                Column(
                    Modifier.fillMaxWidth().padding(16.dp, 40.dp),
                    horizontalAlignment = Alignment.CenterHorizontally,
                    verticalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    val filtering = s.search.isNotBlank()
                    Text(
                        if (filtering) "没有找到相关记录" else if (s.view == "trash") "回收站是空的" else "暂无记录",
                        style = MaterialTheme.typography.bodyLarge
                    )
                    if (filtering) {
                        TextButton(onClick = { vm.search("") }) { Text("清除筛选") }
                    } else if (w.liveBooks.any { it.id == s.view }) {
                        Text("点加号添加第一条记录", color = MaterialTheme.colorScheme.onSurfaceVariant, style = MaterialTheme.typography.bodyMedium)
                    }
                }
            }
        }
    }
    }
    if (purge) Confirm("永久删除 ${selected.size} 条记录？", "正文、密码和历史版本会被清除，无法从回收站恢复。", { purge = false }) { vm.purge(selected); selected = emptySet();selecting=false }
}
fun viewTitle(s: AppState) = s.workspace?.liveBooks?.firstOrNull { it.id == s.view }?.name ?: when (s.view) { "home" -> "工作台"; "star" -> "我的收藏"; "archive" -> "归档记录"; "trash" -> "回收站"; else -> "全部记录" }

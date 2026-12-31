-- Runs in the script interpreter that comes with DaVinci Resolve. Reads one request per line and answers each
-- with one line that starts with "@". Ends when its input closes.
local resolve
local properties = { "ZoomX", "ZoomY", "Pan", "Tilt", "RotationAngle", "Opacity", "CropLeft", "CropRight", "CropTop",
  "CropBottom", "Pitch", "Yaw" }

local function timeline()
  resolve = resolve or bmd.scriptapp("Resolve")
  if not resolve then error("scripting is off", 0) end
  local page = resolve:GetCurrentPage()
  if not page then resolve = nil error("Resolve is not ready", 0) end
  local project = resolve:GetProjectManager():GetCurrentProject()
  return project and project:GetCurrentTimeline(), page
end

local function track(item)
  local place = item:GetTrackTypeAndIndex()
  return place and place[1], place and place[2]
end

local function editing(page) return page == "edit" or page == "cut" end

-- The one selected video clip, or the clip under the playhead when nothing is selected. Other pages have no
-- selection of their own. The second result tells that more than one clip is selected.
local function find(line, page)
  if not line then return nil end
  if not editing(page) then return line:GetCurrentVideoItem() end
  local found, any
  for key, item in pairs(line:GetSelectedClips() or {}) do
    -- Resolve's lists also carry a "__flags" number.
    if type(key) == "number" then
      any = true
      if track(item) == "video" then
        if found then return nil, true end
        found = item
      end
    end
  end
  if any then return found end
  return line:GetCurrentVideoItem()
end

local function clip(line, page) return editing(page) and find(line, page) or nil end

local function editable(line, page)
  local item = clip(line, page)
  if not item then error("no single clip", 0) end
  local _, index = track(item)
  if index and line:GetIsTrackLocked("video", index) then error("track is locked", 0) end
  return item
end

local function set(item, key, value)
  if not item:SetProperty(key, value) then error("Resolve refused " .. key, 0) end
  return string.format("%s=%.4f", key, item:GetProperty(key))
end

local function clamp(value, low, high) return math.max(low, math.min(high, value)) end

-- Drop frame timecode skips the first frame numbers of every minute except each tenth.
local function clock(line)
  local setting = tostring(line:GetSetting("timelineFrameRate"))
  local now = line:GetCurrentTimecode()
  local rate = tonumber(setting:match("[%d.]+"))
  local base = math.floor(rate + 0.5)
  local drop = (setting:find("DF") or now:find(";")) and base / 15 or 0
  local function frames(text)
    local h, m, s, f = text:match("(%d+):(%d+):(%d+)[:;](%d+)")
    local minutes = h * 60 + m
    return (minutes * 60 + s) * base + f - drop * (minutes - math.floor(minutes / 10))
  end
  local function text(frame)
    if drop > 0 then
      local ten, one = base * 600 - drop * 9, base * 60 - drop
      local rest = frame % ten
      frame = frame + drop * 9 * math.floor(frame / ten)
      if rest >= base * 60 then frame = frame + drop * (math.floor((rest - base * 60) / one) + 1) end
    end
    local seconds = math.floor(frame / base)
    return string.format("%02d:%02d:%02d%s%02d", math.floor(seconds / 3600), math.floor(seconds / 60) % 60, seconds % 60,
      drop > 0 and ";" or ":", frame % base)
  end
  return frames(now), frames(line:GetStartTimecode()), text
end

-- Text in an answer has no spaces.
local function plain(text)
  return (tostring(text):gsub("[^%w%-_.~]", function(c) return string.format("%%%02X", c:byte()) end))
end

-- The only marker color that "go marker" stops at, or nil for all.
local filter

-- Every place to stop at, in frames from the start of the timeline.
local places = {}

function places.cut(line)
  local result, first = {}, line:GetStartFrame()
  for index = 1, line:GetTrackCount("video") do
    if line:GetIsTrackEnabled("video", index) then
      for key, item in pairs(line:GetItemListInTrack("video", index) or {}) do
        if type(key) == "number" then
          result[#result + 1] = item:GetStart() - first
          result[#result + 1] = item:GetEnd() - first
        end
      end
    end
  end
  return result
end

function places.marker(line)
  local result = {}
  for frame, marker in pairs(line:GetMarkers() or {}) do
    if type(frame) == "number" and (not filter or marker.color == filter) then result[#result + 1] = frame end
  end
  return result
end

local requests = {}

function requests.get()
  local line, page = timeline()
  local item, many = find(line, page)
  local kind, index
  if item then kind, index = track(item) end
  local state = many and "many" or not item and "none" or not editing(page) and "page"
    or index and line:GetIsTrackLocked("video", index) and "locked" or "ok"
  local result = { "page=" .. plain(page), "state=" .. state, "filter=" .. (filter or "") }
  if item then
    result[#result + 1] = "clip=" .. plain(item:GetName())
    if index then result[#result + 1] = "track=V" .. index end
  end
  if item and editing(page) then
    for _, key in ipairs(properties) do
      local value = item:GetProperty(key)
      if type(value) == "number" then result[#result + 1] = string.format("%s=%.4f", key, value) end
    end
  end
  return table.concat(result, " ")
end

function requests.add(key, amount, low, high)
  local item = editable(timeline())
  return set(item, key, clamp(item:GetProperty(key) + amount, tonumber(low), tonumber(high)))
end

-- Both axes grow by the same factor, which keeps the proportions of the clip.
function requests.zoom(amount)
  local factor = math.exp(amount)
  local item = editable(timeline())
  local x, y = item:GetProperty("ZoomX"), item:GetProperty("ZoomY")
  factor = math.min(factor, 100 / math.max(x, y, 0.01))
  local first = set(item, "ZoomX", math.max(0.01, x) * factor)
  return first .. " " .. set(item, "ZoomY", math.max(0.01, y) * factor)
end

function requests.set(value, ...)
  local item = editable(timeline())
  local result = {}
  for _, key in ipairs({ ... }) do result[#result + 1] = set(item, key, tonumber(value)) end
  return table.concat(result, " ")
end

function requests.jog(count)
  local line = timeline()
  if not line then error("no timeline", 0) end
  local now, start, text = clock(line)
  local last = start + math.max(0, line:GetEndFrame() - line:GetStartFrame() - 1)
  local target = clamp(now + count, start, math.max(last, now))
  if target ~= now and not line:SetCurrentTimecode(text(target)) then error("Resolve refused the position", 0) end
  return ""
end

-- Goes over a number of cuts or markers, and stops at the last one.
function requests.go(what, count)
  local line = timeline()
  if not line then error("no timeline", 0) end
  local now, start, text = clock(line)
  local here, points = now - start, places[what](line)
  local last = math.max(0, line:GetEndFrame() - line:GetStartFrame() - 1)
  local forward = tonumber(count) > 0
  table.sort(points, function(a, b) if forward then return a < b else return a > b end end)
  local target, left = here, math.abs(count)
  for _, point in ipairs(points) do
    point = clamp(point, 0, last)
    if left > 0 and (forward and point > target or not forward and point < target) then target, left = point, left - 1 end
  end
  if target ~= here and not line:SetCurrentTimecode(text(start + target)) then error("Resolve refused the position", 0) end
  return ""
end

-- Takes the next color that the timeline has markers in, then all colors again.
function requests.filter()
  local line = timeline()
  local colors, found = {}, {}
  for frame, marker in pairs(line and line:GetMarkers() or {}) do
    if type(frame) == "number" and not found[marker.color] then
      found[marker.color] = true
      colors[#colors + 1] = marker.color
    end
  end
  table.sort(colors)
  local old = filter
  filter = nil
  for _, color in ipairs(colors) do
    if not old or color > old then filter = color break end
  end
  return "filter=" .. (filter or "")
end

-- Clip markers count from the start of the source, so this needs a clip that plays at its own speed.
function requests.clipmarker(color)
  local line, page = timeline()
  local item = find(line, page)
  if not item then error("no single clip", 0) end
  local _, index = track(item)
  if index and line:GetIsTrackLocked("video", index) then error("track is locked", 0) end
  local now, start = clock(line)
  local offset = now - start - (item:GetStart() - line:GetStartFrame())
  local length = item:GetEnd() - item:GetStart()
  if offset < 0 or offset >= length then error("the playhead is not on the clip", 0) end
  local first, last = item:GetSourceStartFrame(), item:GetSourceEndFrame()
  if not first or not last or math.abs(last - first - length) > 1 then
    error("clip markers need a clip without a speed or frame rate change", 0)
  end
  if not item:AddMarker(item:GetLeftOffset() + offset, color, color, "", 1) then
    error("there is already a marker here", 0)
  end
  return ""
end

-- Writes what the grade of the clip does as a LUT file. Resolve adds the extension.
function requests.lut(path)
  local line = timeline()
  local item = line and line:GetCurrentVideoItem()
  if not item then error("no clip", 0) end
  path = path:gsub("%%(%x%x)", function(code) return string.char(tonumber(code, 16)) end)
  if not item:ExportLUT(resolve.EXPORT_LUT_17PTCUBE, path) then error("Resolve did not export the grade", 0) end
  return ""
end

function requests.marker(color)
  local line = timeline()
  if not line then error("no timeline", 0) end
  local now, start = clock(line)
  if not line:AddMarker(now - start, color, color, "", 1) then error("there is already a marker here", 0) end
  return ""
end

for input in io.lines() do
  local words = {}
  for word in input:gmatch("%S+") do words[#words + 1] = word end
  local request = requests[table.remove(words, 1)]
  local ok, result = pcall(request or error, unpack(words))
  -- A stale connection is made again for the next request.
  if not ok then resolve = nil end
  io.write(ok and "@ok " or "@error ", (tostring(result):gsub("[\r\n]", " ")), "\n")
  io.flush()
end

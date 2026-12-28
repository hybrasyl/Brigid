-- one pursuit for each type of dialogue

function OnSpawn()
  origin.AddPursuit(world.NewDialogSequence("Pages",
    world.NewDialog("The first page."),
    world.NewDialog("The second page.")))

  local options = world.NewDialogOptions()
  options.AddOption("Red", "source.SystemMessage(\"smoke: red\")")
  options.AddOption("Blue", "source.SystemMessage(\"smoke: blue\")")
  origin.AddPursuit(world.NewDialogSequence("Choices", world.NewOptionsDialog("Which color?", options)))

  origin.AddPursuit(world.NewDialogSequence("Question",
    world.NewTextDialog("What is your quest?", "Quest:", "Think.", 20, "", "source.SystemMessage(\"smoke: \" .. player_response)")))
end
